using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class FeedingTests
{
    private readonly ManualGameClock _clock = new ManualGameClock(new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
    private readonly GameWorld _world;
    private readonly Character _c;
    private readonly FeedingConfig _cfg;

    public FeedingTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(7721, _clock);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _cfg = _world.Content.Foods.Feeding!;
        _cfg.RandomAllergyChance = 0;
        _c = Character.CreateNew("Feeder");
        _c.Lang = "en";
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        Go(_c, TownRoom.Tavern);
        Run("godmode on");
    }

    private MonsterSpawn Barkeep => _world.State.LiveNpcs.Single(n => n.TemplateId == "barkeep");
    private CommandResult Run(string command) => _world.ExecuteText(_c.Name, command);
    private static string Text(CommandResult r, string? who = null) =>
        string.Join("\n", r.Messages.Where(m => who == null || m.ActorName == who).Select(m => ColorMarkup.Strip(m.Text)));

    private void Go(Character c, TownRoom room)
    {
        c.Area = AreaKind.Town;
        c.TownRoom = room;
        _world.ExecuteText(c.Name, "look");
    }

    private Item Give(string food)
    {
        var f = _world.Content.Foods.Find(food)!;
        var item = new Item { Name = f.En, ZhName = f.Zh, ShortId = f.Id, Kind = ItemKind.Food };
        _c.Inventory.Add(item);
        return item;
    }

    private void Always(bool accept)
    {
        _cfg.MinAcceptance = accept ? 1 : 0;
        _cfg.MaxAcceptance = accept ? 1 : 0;
    }

    [Fact]
    public void Refused_food_is_not_consumed()
    {
        var food = Give("mango");
        Always(false);
        var r = Run("feed bar man");
        Assert.Contains(food, _c.Inventory);
        Assert.Contains("You keep the food.", Text(r, _c.Name));
        Assert.Empty(Barkeep.Statuses);
        Assert.DoesNotMatch(@"\d", Text(r, _c.Name));

        _c.Inventory.Remove(food);
        var missing = Run("offer barkeep mango");
        Assert.False(missing.Ok);
        Assert.Contains("do not have that food", Text(missing, _c.Name));

        var potion = new Item { Name = "Potion", ShortId = "potion", Kind = ItemKind.Potion };
        _c.Inventory.Add(potion);
        Assert.False(Run("feed barkeep potion").Ok);
        Assert.Contains(potion, _c.Inventory);
    }

    [Fact]
    public void Eaten_food_applies_a_timed_buff_and_a_final_food_tag()
    {
        var witness = Character.CreateNew("Witness");
        witness.Lang = "zh-TW";
        _world.Join(witness);
        Go(witness, TownRoom.Tavern);

        var npc = Barkeep;
        npc.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = _clock.NowMs + 300000 });
        var food = Give("mango");
        Always(true);
        var before = _world.GetNpcMood(npc, _world.GetPlayer(_c.Name));
        var r = Run("offer 1.bar 1.man");
        Assert.True(r.Ok, Text(r));
        Assert.DoesNotContain(food, _c.Inventory);
        var status = Assert.Single(npc.Statuses, s => s.Id == "food:mango");
        Assert.True(status.EarnedFromFeeding);
        Assert.True(status.ExpiresAtMs > _clock.NowMs);
        Assert.True(_world.GetNpcMood(npc, _world.GetPlayer(_c.Name)) > before);

        var label = ColorMarkup.Strip(EntityLabel.Creature(npc, "en", 1, 1));
        Assert.EndsWith("(Mango)", label);
        Assert.True(label.Contains("(Weak") && label.IndexOf("(Weak", StringComparison.Ordinal) < label.IndexOf("(Mango)", StringComparison.Ordinal));
        var zhLabel = ColorMarkup.Strip(EntityLabel.Creature(npc, "zh-TW", 1, 1));
        Assert.EndsWith("(芒果)", zhLabel);

        Assert.Contains("You offer Mango (mango)", Text(r, _c.Name));
        Assert.Contains("Feeder把芒果 (mango)遞給", Text(r, "Witness"));
        Assert.Contains("offers you", ColorMarkup.Strip(npc.Feeding!.LastTargetMessage.En));
        Assert.Contains("遞給你", ColorMarkup.Strip(npc.Feeding.LastTargetMessage.Zh));
        Assert.DoesNotMatch(@"\d", Text(r));

        var look = Text(Run("look barkeep"), _c.Name);
        Assert.Contains("[Mango]", look);
        Assert.Contains("steady", look);
        var web = _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" && e.Target == "barkeep");
        Assert.Contains("(Mango — steady)", web.State);

        // The buff also affects the NPC in combat.
        Run("kill barkeep");
        var unit = _world.State.Battles[_world.GetPlayer(_c.Name)!.BattleId!].Units.Single(u => u.IsMonster);
        var withBuff = EffectRuntime.EffectiveAtk(unit, null);
        unit.Statuses.Remove(status);
        var without = EffectRuntime.EffectiveAtk(unit, null);
        unit.Statuses.Add(status);
        Assert.True(withBuff > without);

        Run("flee");
        _clock.Advance(_world.Content.Foods.Find("mango")!.DurationMs + 1000);
        _world.TickCombat();
        Assert.DoesNotContain(npc.Statuses, s => s.Id == "food:mango");
    }

    [Fact]
    public void Allergen_applies_timed_allergic_status_and_npc_remembers_it()
    {
        var npc = Barkeep;
        var food = Give("guava");
        Always(true);
        var viewer = _world.GetPlayer(_c.Name);
        var before = _world.GetNpcMood(npc, viewer);
        var r = Run("feed barkeep guava");
        Assert.True(r.Ok, Text(r));
        Assert.DoesNotContain(food, _c.Inventory);
        var allergic = Assert.Single(npc.Statuses);
        Assert.Equal("allergic", allergic.Id);
        Assert.True(allergic.ExpiresAtMs > _clock.NowMs);
        Assert.True(_world.GetNpcMood(npc, viewer) < before);
        Assert.EndsWith("(Allergic)", ColorMarkup.Strip(EntityLabel.Creature(npc, "en", 1, 1)));
        Assert.EndsWith("(過敏)", ColorMarkup.Strip(EntityLabel.Creature(npc, "zh-TW", 1, 1)));
        Assert.Contains("guava", npc.Feeding!.KnownAllergies);

        _cfg.KnownAllergyRefusalChance = 1;
        var again = Give("guava");
        var refused = Run("feed barkeep guava");
        Assert.Contains(again, _c.Inventory);
        Assert.Contains("jumps back", Text(refused, _c.Name));

        _clock.Advance(_cfg.AllergyDurationMs + 1000);
        _world.TickCombat();
        Assert.DoesNotContain(npc.Statuses, s => s.Id == "allergic");
        Assert.Contains("guava", npc.Feeding.KnownAllergies);
    }

    [Fact]
    public void Bad_mood_refuses_more_often_over_a_sample()
    {
        var npc = Barkeep;
        const int samples = 400;
        int Refusals(double mood)
        {
            var refused = 0;
            for (var i = 0; i < samples; i++)
            {
                var item = Give("cabbage");
                _world.GetNpcMood(npc, _world.GetPlayer(_c.Name));
                npc.Feeding!.Mood = mood;
                Run("feed barkeep cabbage");
                if (_c.Inventory.Contains(item))
                {
                    refused++;
                    _c.Inventory.Remove(item);
                }
            }
            return refused;
        }

        var good = Refusals(80);
        var bad = Refusals(-80);
        Assert.True(bad > good + samples / 3, $"Bad mood refusals: {bad}; good mood refusals: {good}.");
    }

    [Fact]
    public void Mood_changes_with_attacks_time_and_the_players_time_zone()
    {
        var npc = Barkeep;
        var viewer = _world.GetPlayer(_c.Name)!;
        _c.TimeZoneId = "Asia/Taipei"; // 12:00 local
        var midday = _world.GetNpcMood(npc, viewer);
        _c.TimeZoneId = "UTC"; // 04:00 local
        var night = _world.GetNpcMood(npc, viewer);
        Assert.True(midday > night);
        _c.TimeZoneId = "Asia/Taipei";

        var stored = npc.Feeding!.Mood;
        _clock.Advance(_cfg.MoodDriftIntervalMs);
        _world.TickCombat();
        Assert.NotEqual(stored, npc.Feeding.Mood);

        var before = npc.Feeding.Mood;
        Run("kill barkeep");
        Assert.True(npc.Feeding.Mood < before);
    }

    [Fact]
    public void Ordinal_targets_and_web_picker_feed_the_selected_npc_and_food()
    {
        var first = Barkeep;
        var second = new MonsterSpawn
        {
            PlacementId = "feed-second", TemplateId = "barkeep", Kind = "npc",
            Name = first.Name, ZhName = first.ZhName, Hp = 100, MaxHp = 100
        };
        _world.State.LiveNpcs.Add(second);
        var place = _world.State.LivePlacement[first.PlacementId];
        _world.State.LivePlacement[second.PlacementId] = new NpcPlacement
        {
            Id = second.PlacementId, TemplateId = "barkeep", MapId = place.MapId, X = place.X, Y = place.Y
        };
        Always(true);

        var a = Give("mango");
        var b = Give("mango");
        var c = Give("cabbage");
        _c.Inventory.Add(new Item { Name = "Rock", ShortId = "rock", Kind = ItemKind.Misc });
        Assert.True(Run("feed 2.b 2.m").Ok);
        Assert.Contains(a, _c.Inventory);
        Assert.DoesNotContain(b, _c.Inventory);
        Assert.Empty(first.Statuses);
        Assert.Contains(second.Statuses, s => s.Id == "food:mango");

        var entities = _world.BuildWebEntities(_c.Name).Where(e => e.Type == "npc" && e.Name.EndsWith("Barkeep")).ToList();
        Assert.Equal(2, entities.Count);
        var chosen = entities.Single(e => e.Target == "2.barkeep");
        var feed = chosen.Actions.Single(x => x.Id == "feed");
        Assert.Equal("請吃…", feed.Zh);
        Assert.Equal(2, feed.Choices.Count);
        var result = _world.ExecuteWebEntity(_c.Name, chosen.Ref, "feed", feed.Choices[1].Id, "");
        Assert.True(result.Ok, Text(result));
        Assert.DoesNotContain(c, _c.Inventory);
        Assert.Contains(a, _c.Inventory);
        Assert.Contains(second.Statuses, s => s.Id == "food:cabbage");
        Assert.Empty(first.Statuses);
    }
}
