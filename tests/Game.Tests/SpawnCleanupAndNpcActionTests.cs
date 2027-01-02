using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class SpawnCleanupAndNpcActionTests
{
    private readonly ManualGameClock _clock = new ManualGameClock();
    private readonly GameWorld _world;
    private readonly Character _c;

    public SpawnCleanupAndNpcActionTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(4414, _clock);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _c = Character.CreateNew("Visitor");
        _c.Lang = "en";
        _c.Gold = 1000;
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        Run("godmode on");
    }

    private CommandResult Run(string command) => _world.ExecuteText(_c.Name, command);
    private static string Text(CommandResult r) => string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));

    private void Go(TownRoom room)
    {
        _c.Area = AreaKind.Town;
        _c.TownRoom = room;
        Run("look");
    }

    private static List<(string Ref, string Label)> Links(string markup) =>
        Regex.Matches(markup, "\uE000[^|]+\\|([^\uE001]+)\uE001([^\uE002]*)\uE002")
            .Select(m => (m.Groups[1].Value, Regex.Replace(m.Groups[2].Value, "\x1b\\[[0-9;]*m", "")))
            .ToList();

    private List<(string Ref, string Label)> LookLinks() =>
        Links(_world.AnnotateWebText(_c.Name, string.Join("\n", Run("look").Messages.Where(m => m.ActorName == _c.Name).Select(m => m.Text)), true));

    private MonsterSpawn Npc(string id) => _world.State.LiveNpcs.Single(n => n.TemplateId == id);

    private WebEntity Entity(string id) =>
        _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" &&
            (e.Target == id || e.Name == Npc(id).Name || e.Name == Npc(id).ZhName));

    private CommandResult Act(WebEntity entity, string action, Func<WebEntityAction, bool>? pick = null)
    {
        var current = _world.BuildWebEntities(_c.Name).Single(e => e.Ref == entity.Ref);
        var a = current.Actions.SingleOrDefault(x => x.Id == action);
        Assert.True(a != null, $"Missing {action} on {current.Name}: {string.Join(",", current.Actions.Select(x => x.Id))}");
        var choice = "";
        if (a!.Choices.Count > 0)
            choice = (pick == null ? a.Choices[0] : a.Choices.First(pick)).Id;
        var result = _world.ExecuteWebEntity(_c.Name, current.Ref, action, choice, "");
        Assert.True(result.Ok, $"{action} {choice} on {current.Name}: {Text(result)}");
        return result;
    }

    private static void AssertPlain(MonsterSpawn creature)
    {
        Assert.Empty(creature.Modifiers);
        Assert.Empty(creature.Statuses);
    }

    [Fact]
    public void Npcs_spawn_plain_and_remain_strong()
    {
        var npcs = _world.State.LiveNpcs.Where(n => n.Kind == "npc").ToList();
        Assert.True(npcs.Count >= 15);
        foreach (var npc in npcs)
        {
            AssertPlain(npc);
            var template = _world.Content.FindTemplate(npc.TemplateId)!;
            if (template.Provokable)
            {
                Assert.Equal(template.Atk, npc.Atk);
                Assert.Equal(template.Hp, npc.MaxHp);
            }
        }

        foreach (var template in _world.Content.Templates.Where(t => !t.IsMonster))
        {
            for (var i = 0; i < 20; i++)
            {
                var spawn = _world.Content.Spawn(new NpcPlacement { Id = "test-" + i, TemplateId = template.Id, MapId = MapIds.Town }, 1);
                spawn.Modifiers.Add(new AppliedModifier { Id = "feral" });
                spawn.Statuses.Add(new ActiveStatus { Id = "berserk" });
                EffectRuntime.RollCreature(_world.State.Rng, spawn);
                AssertPlain(spawn);
            }
        }

        // A respawned NPC is plain as well.
        var barkeep = Npc("barkeep");
        barkeep.Modifiers.Add(new AppliedModifier { Id = "cursed" });
        barkeep.Statuses.Add(new ActiveStatus { Id = "food:pineapple" });
        _world.State.LiveNpcs.Remove(barkeep);
        _world.State.DeadPlacements.Add(barkeep.PlacementId);
        _world.State.RespawnAt[barkeep.PlacementId] = _clock.NowMs + 1000;
        _clock.Advance(2000);
        _world.TickCombat();
        var respawned = Npc("barkeep");
        Assert.NotSame(barkeep, respawned);
        AssertPlain(respawned);
    }

    [Fact]
    public void Food_buffs_only_come_from_a_player_eating_food()
    {
        // Even an old content file with the legacy settings must not give food buffs to creatures.
        _world.Content.Foods.MonsterFoodChance = 1;
        _world.Content.Foods.MonsterMaxFoods = 3;
        Assert.Null(_world.ApplyContent(_world.Content));

        foreach (var creature in _world.State.LiveNpcs)
            Assert.DoesNotContain(creature.Statuses, EffectRuntime.IsFoodStatus);

        var rng = new Random(14);
        for (var i = 0; i < 2000; i++)
        {
            foreach (var id in new[] { "goblin", "slime", "skeleton", "barkeep", "orc", "angel" })
            {
                var spawn = new MonsterSpawn
                {
                    TemplateId = id, Name = id, Kind = id == "barkeep" ? "npc" : "monster",
                    Hp = 10, MaxHp = 10, Atk = 2, Elite = i % 2 == 0
                };
                EffectRuntime.RollCreature(rng, spawn);
                Assert.DoesNotContain(spawn.Statuses, EffectRuntime.IsFoodStatus);
            }
        }

        Assert.DoesNotContain(_c.Statuses, EffectRuntime.IsFoodStatus);
        _c.Inventory.Add(new Item { Name = "Pineapple", ZhName = "鳳梨", ShortId = "pineapple", Kind = ItemKind.Food });
        Assert.True(Run("eat pineapple").Ok);
        var food = Assert.Single(_c.Statuses, s => s.Id == "food:pineapple");
        Assert.True(food.ExpiresAtMs > _clock.NowMs);

        var legacy = new MonsterSpawn
        {
            TemplateId = "barkeep", Name = "Barkeep", Kind = "npc", Hp = 10, MaxHp = 10,
            Statuses = new List<ActiveStatus> { new ActiveStatus { Id = "food:pineapple" } }
        };
        Assert.DoesNotContain("Pineapple", ColorMarkup.Strip(EntityLabel.Creature(legacy, "en", 1, 1)));
    }

    [Fact]
    public void Spawn_modifiers_are_rare_and_follow_configured_rates()
    {
        const int count = 4000;
        var rng = new Random(20270102);
        int creature = 0, innate = 0, item = 0, chest = 0, quality = 0, enchant = 0, sockets = 0, plainItems = 0;

        for (var i = 0; i < count; i++)
        {
            var id = new[] { "goblin", "slime", "skeleton" }[i % 3];
            var m = new MonsterSpawn { TemplateId = id, Name = id, Hp = 20, MaxHp = 20, Atk = 5, Def = 2 };
            EffectRuntime.RollCreature(rng, m);
            if (m.Modifiers.Count > 0) creature++;
            if (m.Statuses.Count > 0) innate++;
            Assert.True(m.Modifiers.Count <= 1);
            Assert.All(m.Modifiers, x => Assert.DoesNotContain(x.Id, _world.Content.Modifiers.ExcludedAtSpawn));

            var equipment = new Item { Name = "Sword", ShortId = "rusty-test-sword", Kind = ItemKind.Weapon, AtkBonus = 2 };
            EffectRuntime.FinishItem(rng, equipment);
            if (equipment.Modifiers.Count > 0) item++;
            if (!string.IsNullOrEmpty(equipment.QualityId)) quality++;
            if (equipment.Enchantments.Count > 0) enchant++;
            if (equipment.SocketCount > 0) sockets++;
            if (equipment.Modifiers.Count == 0 && string.IsNullOrEmpty(equipment.QualityId) &&
                equipment.Enchantments.Count == 0 && equipment.SocketCount == 0) plainItems++;

            var c = new Chest();
            EffectRuntime.RollChest(rng, c);
            if (c.Modifiers.Count > 0) chest++;
        }

        void Low(int n, double expected)
        {
            var rate = (double)n / count;
            Assert.InRange(rate, Math.Max(0, expected - 0.025), expected + 0.025);
            Assert.True(rate < 0.15);
        }

        Low(creature, 0.10);
        Low(innate, 0);
        Low(item, 0.10);
        Low(chest, 0.10);
        Low(quality, 0.05);
        Low(enchant, 0.04);
        Low(sockets, 0.10 * 3 / 4); // The weapon socket roll ranges from zero to three.
        Assert.True((double)plainItems / count > 0.65);

        // Turning the configured modifiers off makes every new entity plain.
        _world.Content.Modifiers.CreatureNoneChance = 1;
        _world.Content.Modifiers.ItemNoneChance = 1;
        _world.Content.Modifiers.ChestNoneChance = 1;
        for (var i = 0; i < 100; i++)
        {
            var m = new MonsterSpawn { TemplateId = "goblin", Hp = 10, MaxHp = 10, Atk = 1 };
            EffectRuntime.RollCreature(rng, m);
            Assert.Empty(m.Modifiers);
            var c = new Chest();
            EffectRuntime.RollChest(rng, c);
            Assert.Empty(c.Modifiers);
        }
    }

    [Fact]
    public void Innate_statuses_are_limited_to_matching_or_elite_monsters()
    {
        var rng = new Random(77);
        var berserk = 0;
        var holy = 0;
        const int count = 4000;
        for (var i = 0; i < count; i++)
        {
            MonsterSpawn Make(string id, bool elite = false) =>
                new MonsterSpawn { TemplateId = id, Name = id, Hp = 10, MaxHp = 10, Atk = 2, Elite = elite };

            var orc = Make("orc");
            EffectRuntime.RollCreature(rng, orc);
            Assert.All(orc.Statuses, s => Assert.Equal("berserk", s.Id));
            berserk += orc.Statuses.Count;

            var angel = Make("angel");
            EffectRuntime.RollCreature(rng, angel);
            Assert.All(angel.Statuses, s => Assert.Equal("holy-light", s.Id));
            holy += angel.Statuses.Count;

            var goblin = Make("goblin", true);
            EffectRuntime.RollCreature(rng, goblin);
            Assert.All(goblin.Statuses, s => Assert.Equal("berserk", s.Id));
        }
        Assert.InRange((double)berserk / count, 0.015, 0.05);
        Assert.InRange((double)holy / count, 0.015, 0.05);
    }

    [Fact]
    public void Legacy_entities_are_cleaned_on_reload_while_event_statuses_remain()
    {
        Go(TownRoom.Tavern);
        var barkeep = Npc("barkeep");
        var baseAtk = barkeep.Atk;
        barkeep.SpawnRollVersion = 0;
        barkeep.Modifiers.Add(new AppliedModifier { Id = "feral" });
        barkeep.Atk = (int)Math.Round(baseAtk * 1.15);
        barkeep.Statuses.Add(new ActiveStatus { Id = "food:pineapple" });
        barkeep.Statuses.Add(new ActiveStatus { Id = "berserk" });
        barkeep.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = _clock.NowMs + 60000 });
        var chest = new Chest
        {
            ModifiersRolled = true,
            Modifiers = new List<AppliedModifier> { new AppliedModifier { Id = "dusty" }, new AppliedModifier { Id = "iron" } }
        };
        _world.Map[1, 1].Chests.Add(chest);
        var ground = new Item
        {
            Name = "Sword", ShortId = "sword", Kind = ItemKind.Weapon, EffectsRolled = true,
            QualityId = "legendary",
            Modifiers = new List<AppliedModifier> { new AppliedModifier { Id = "sharp" }, new AppliedModifier { Id = "rusty" } }
        };
        _world.State.TownGround[TownRoom.Tavern].Add(ground);

        var upgraded = new Item
        {
            Name = "My Sword", ShortId = "sword", Kind = ItemKind.Weapon, EffectsRolled = true,
            UpgradeLevel = 3, QualityId = "fine"
        };
        _c.Inventory.Add(upgraded);

        var reloaded = new GameWorld(_world.State);
        Assert.Empty(barkeep.Modifiers);
        Assert.Equal(baseAtk, barkeep.Atk);
        Assert.Equal("weaken", Assert.Single(barkeep.Statuses).Id);
        Assert.True(chest.Modifiers.Count <= 1);
        Assert.True(ground.Modifiers.Count <= 1);
        Assert.Equal(EffectRuntime.CurrentSpawnVersion, ground.SpawnRollVersion);
        Assert.Equal(3, upgraded.UpgradeLevel);
        Assert.Equal("fine", upgraded.QualityId);

        // Event-driven statuses still appear after migration.
        EffectRuntime.ApplyStatus(barkeep.Statuses, "bless", _clock.NowMs);
        _ = new GameWorld(_world.State);
        Assert.Contains(barkeep.Statuses, s => s.Id == "bless");
        Assert.Contains(reloaded.BuildWebEntities(_c.Name), e => e.Type == "npc");
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Every_town_npc_links_to_its_own_actions(string lang)
    {
        _c.Lang = lang;
        var seen = new HashSet<string>();
        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            Go(room);
            var links = LookLinks();
            var context = _world.BuildPlayContext(_c.Name);
            _world.AttachWebEntities(_c.Name, context);
            var entities = _world.BuildWebEntities(_c.Name);
            foreach (var entity in entities.Where(e => e.Type == "npc"))
            {
                seen.Add(entity.Target);
                Assert.Contains(links, l => l.Ref == entity.Ref);
                Assert.Contains(context.Entities, e => e.Kind == "npc" && e.Ref == entity.Ref);
                Assert.Contains("NPC", entity.State);
                Act(entity, "look");
                Act(entity, "talk");
            }
        }
        Assert.Equal(15, seen.Count);

        var descriptions = new (TownRoom Room, string Id, string En, string Zh)[]
        {
            (TownRoom.Tavern, "barkeep", "keeper", "酒館老闆"),
            (TownRoom.Tavern, "scout", "scouts", "歇腳的斥候"),
            (TownRoom.Square, "merchant", "Merchants", "攤販"),
            (TownRoom.Square, "adventurer", "adventurers", "冒險者"),
            (TownRoom.Hall, "guildmaster", "warrior trainer", "戰士導師"),
            (TownRoom.Tower, "archmage", "mage trainer", "法師導師"),
            (TownRoom.Alley, "roguemaster", "rogue trainer", "盜賊導師"),
            (TownRoom.Temple, "highpriest", "cleric trainer", "牧師導師"),
            (TownRoom.Stage, "traveler", "travelers", "旅人")
        };
        foreach (var d in descriptions)
        {
            Go(d.Room);
            var entity = Entity(d.Id);
            var phrase = lang == "en" ? d.En : d.Zh;
            var links = LookLinks();
            Assert.True(links.Any(l => l.Ref == entity.Ref && l.Label.Contains(phrase, StringComparison.OrdinalIgnoreCase) &&
                                       !l.Label.Contains("(" + d.Id + ")")),
                $"Description in {d.Room} ({lang}) should link '{phrase}' to {d.Id}. Links: " +
                string.Join(" | ", links.Select(l => l.Label)));
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Modified_and_duplicate_npcs_keep_exact_targeting(string lang)
    {
        _c.Lang = lang;
        Go(TownRoom.Tavern);
        var first = Npc("barkeep");
        var second = new MonsterSpawn
        {
            PlacementId = "ambient-barkeep-2", TemplateId = "barkeep", Kind = "npc",
            Name = first.Name, ZhName = first.ZhName, Hp = 60000, MaxHp = 60000, Atk = 1800, Def = 90, Level = 90
        };
        _world.State.LiveNpcs.Add(second);
        var placement = _world.State.LivePlacement[first.PlacementId];
        _world.State.LivePlacement[second.PlacementId] = new NpcPlacement
        {
            Id = second.PlacementId, TemplateId = "barkeep", MapId = placement.MapId, X = placement.X, Y = placement.Y
        };

        first.Modifiers.Add(new AppliedModifier { Id = "feral" });
        first.Modifiers.Add(new AppliedModifier { Id = "veteran" });
        first.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = _clock.NowMs + 60000 });
        second.Modifiers.Add(new AppliedModifier { Id = "one-eyed" });
        second.Statuses.Add(new ActiveStatus { Id = "bless", ExpiresAtMs = _clock.NowMs + 60000 });

        var npcs = _world.BuildWebEntities(_c.Name).Where(e => e.Type == "npc").ToList();
        var a = npcs.Single(e => e.Name.Contains(lang == "en" ? "Feral" : "兇殘"));
        var b = npcs.Single(e => e.Name.Contains(lang == "en" ? "One-Eyed" : "獨眼"));
        var links = LookLinks();
        Assert.Contains(links, l => l.Ref == a.Ref);
        Assert.Contains(links, l => l.Ref == b.Ref);

        var context = _world.BuildPlayContext(_c.Name);
        _world.AttachWebEntities(_c.Name, context);
        Assert.Contains(context.Entities, e => e.Ref == a.Ref && e.Name == ColorMarkup.Strip(EntityLabel.Creature(first, lang, 1, 1)));
        Assert.Contains(context.Entities, e => e.Ref == b.Ref && e.Name == ColorMarkup.Strip(EntityLabel.Creature(second, lang, 1, 1)));

        var label = ColorMarkup.Strip(EntityLabel.Creature(second, lang, 1, 1));
        var looked = Run("look " + label);
        Assert.True(looked.Ok, Text(looked));
        Assert.Contains(lang == "en" ? "One-Eyed" : "獨眼", Text(looked));
        var resolved = TargetResolver.Resolve(new List<MonsterSpawn> { first, second }, TargetResolver.MonsterIds, label, lang);
        Assert.Same(second, resolved.Value);

        Assert.Contains(lang == "en" ? "One-Eyed" : "獨眼", Text(Act(b, "look")));
        Act(b, "talk");
        Act(b, "kill");
        var battle = _world.State.Battles[_world.GetPlayer(_c.Name)!.BattleId!];
        var target = battle.Units.Single(u => u.Id == battle.FindUnit(_c.Name)!.TargetId);
        Assert.Equal(second.PlacementId, target.PlacementId);
    }

    [Fact]
    public void Shop_trainer_and_generic_npc_actions_work()
    {
        Go(TownRoom.Tavern);
        var bark = Entity("barkeep");
        Act(bark, "list");
        var gold = _c.Gold;
        Act(bark, "buy", c => c.Id == "buy:pineapple");
        Assert.Contains(_c.Inventory, i => i.ShortId == "pineapple");
        Assert.True(_c.Gold < gold);
        Act(bark, "sell", c => c.En.Contains("Pineapple"));
        Assert.DoesNotContain(_c.Inventory, i => i.ShortId == "pineapple");

        Go(TownRoom.Hall);
        var trainer = Entity("guildmaster");
        Act(trainer, "join");
        _c.Exp = 10000;
        _c.Gold = 10000;
        Act(trainer, "train");
        Assert.Contains(_c.SkillLevels.Values, level => level > 0);

        Go(TownRoom.Square);
        var person = _world.Content.Spawn(new NpcPlacement { Id = "generic-person", TemplateId = "person", MapId = MapIds.Town }, 1);
        _world.State.LiveNpcs.Add(person);
        _world.State.LivePlacement[person.PlacementId] = new NpcPlacement
        {
            Id = "generic-person", TemplateId = "person", MapId = MapIds.Town, X = _c.X, Y = _c.Y
        };
        var generic = _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" && e.Target == "person");
        Act(generic, "look");
        Act(generic, "talk");
    }
}
