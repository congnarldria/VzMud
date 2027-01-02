using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class RoomDescriptionDeduplicationTests
{
    private readonly ManualGameClock _clock = new ManualGameClock();
    private readonly GameWorld _world;
    private Character _c = null!;

    public RoomDescriptionDeduplicationTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(7319, _clock);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
    }

    private void Setup(string lang, TownRoom room = TownRoom.Tavern)
    {
        _c = Character.CreateNew("Visitor");
        _c.Lang = lang;
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        _c.Area = AreaKind.Town;
        _c.TownRoom = room;
        Raw();
    }

    private void Describe(string en, string zh)
    {
        var room = _world.State.Content.Rooms.First(r => r.MapId == MapIds.Town && r.Room == "tavern");
        room.Custom = true;
        room.Description = en;
        room.ZhDescription = zh;
    }

    private string Raw() => _world.ExecuteText(_c.Name, "look").Messages
        .First(m => m.ActorName == _c.Name && ColorMarkup.Strip(m.Text).Length > 0).Text;

    private static string Clean(string text)
    {
        text = Regex.Replace(text, "\uE003[^\uE004]*\uE004", "");
        text = Regex.Replace(text, "\uE000[^\uE001]*\uE001", "").Replace("\uE002", "");
        return Regex.Replace(ColorMarkup.Strip(text), "\x1b\\[[0-9;]*m", "");
    }

    private static List<(string Type, string Ref, string Label)> Links(string markup) =>
        Regex.Matches(markup, "\uE000([^|]+)\\|([^\uE001]+)\uE001([^\uE002]*)\uE002")
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value, Clean(m.Groups[3].Value))).ToList();

    private string Web(bool color = true) => _world.AnnotateWebText(_c.Name, Raw(), color);

    private string? Here(string text)
    {
        var prefix = _c.Lang == "zh-TW" ? "這裡有：" : "Here: ";
        return Clean(text).Split('\n').Select(l => l.TrimEnd('\r')).FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
    }

    private MonsterSpawn Npc(string id) => _world.State.LiveNpcs.Single(n => n.TemplateId == id);
    private string Label(MonsterSpawn n) => ColorMarkup.Strip(EntityLabel.Creature(n, _c.Lang, 1, 1));

    private static void AssertBalanced(string markup)
    {
        var rest = Regex.Replace(markup, "\uE000[^\uE001]+\uE001[^\uE002]*\uE002", "");
        Assert.DoesNotContain('\uE000', rest);
        Assert.DoesNotContain('\uE001', rest);
        Assert.DoesNotContain('\uE002', rest);
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en", false)]
    [InlineData("zh-TW", true)]
    [InlineData("zh-TW", false)]
    public void Described_npcs_are_not_repeated_and_fully_covered_line_is_omitted(string lang, bool color)
    {
        Setup(lang);
        var raw = Raw();
        var web = _world.AnnotateWebText(_c.Name, raw, color);
        Assert.Null(Here(web));
        AssertBalanced(web);
        foreach (var line in web.Split((char)10))
        {
            var marker = line.IndexOf((char)0xE003);
            if (marker >= 0) Assert.Equal(0, marker);
        }

        var clean = Clean(web);
        Assert.DoesNotContain("\n\n", clean.Replace("\r", ""));

        // Plain output does not label NPCs in its description, so keep its full list.
        var plainHere = Here(raw);
        Assert.NotNull(plainHere);
        Assert.Contains(Label(Npc("barkeep")), plainHere!);
        Assert.Contains(Label(Npc("scout")), plainHere!);

        foreach (var id in new[] { "barkeep", "scout" })
        {
            var npc = Npc(id);
            var entity = _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" && e.Target == id);
            Assert.Single(Links(web).Where(l => l.Ref == entity.Ref));
            var talk = _world.ExecuteWebEntity(_c.Name, entity.Ref, "talk", "", "");
            Assert.True(talk.Ok, string.Join("\n", talk.Messages.Select(m => m.Text)));
            var look = _world.ExecuteText(_c.Name, "look " + id);
            Assert.True(look.Ok);
            var context = _world.BuildPlayContext(_c.Name);
            Assert.Contains(context.Entities, e => e.Kind == "npc" && e.Id == id);
            Assert.Contains(_world.State.LiveNpcs, n => ReferenceEquals(n, npc));
        }

        var map = _world.ExecuteText(_c.Name, "map");
        Assert.True(map.Ok);
        Assert.NotEmpty(map.Messages);
        var snapshot = _world.BuildSnapshot(_c.Name);
        Assert.NotNull(snapshot);
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en", false)]
    [InlineData("zh-TW", true)]
    [InlineData("zh-TW", false)]
    public void Omitting_described_npcs_keeps_following_lines_separate(string lang, bool color)
    {
        Setup(lang);
        var other = Character.CreateNew("Alice");
        _world.Join(other);
        other.Area = AreaKind.Town;
        other.TownRoom = TownRoom.Tavern;
        _world.ExecuteText(other.Name, "look");

        var web = Web(color);
        Assert.Null(Here(web));
        AssertBalanced(web);
        var lines = Clean(web).Replace("\r", "").Split('\n');
        var present = lines.Single(l => l.Contains("Alice") && l.Contains(lang == "en" ? "Present:" : "在場："));
        Assert.StartsWith(lang == "en" ? "Present:" : "在場：", present);
        foreach (var line in web.Split('\n'))
        {
            var marker = line.IndexOf('\uE003');
            if (marker < 0) continue;
            // Carriage returns retained from a deleted preceding line may precede the marker.
            var prefix = Regex.Replace(line.Substring(0, marker), "\x1b\\[[0-9;]*m", "");
            Assert.True(prefix.Length == 0 || prefix == "\r", line);
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Unmentioned_npcs_monsters_players_and_items_remain_listed(string lang)
    {
        Setup(lang);
        var other = Character.CreateNew("Alice");
        _world.Join(other);
        other.Area = AreaKind.Town;
        other.TownRoom = TownRoom.Tavern;
        _world.ExecuteText(other.Name, "look");

        _world.State.TownGround[TownRoom.Tavern].Add(new Item { Name = "Pineapple", ZhName = "鳳梨", ShortId = "pineapple", Kind = ItemKind.Misc });
        Describe("Quiet tables fill the room.\nThe keeper waits here, and Alice might take a pineapple.",
                 "房間裡擺著安靜的桌子。\n酒館老闆在這裡等待，Alice 可能會拿鳳梨。");

        var web = Web();
        var here = Here(web);
        Assert.NotNull(here);
        Assert.DoesNotContain("(barkeep)", here!);
        Assert.Contains("(scout)", here!);
        Assert.Contains("Alice", Clean(web).Split('\n').Single(l => l.StartsWith(lang == "en" ? "Present:" : "在場：")));
        Assert.Contains(Clean(web).Split('\n'), l => (l.StartsWith("On the ground") || l.StartsWith("地上")) && l.Contains("(pineapple)"));
        AssertBalanced(web);

        Describe("Quiet tables fill the room.", "房間裡擺著安靜的桌子。");
        var raw = Raw();
        Assert.Equal(ColorMarkup.ToAnsi(raw, true), Regex.Replace(Regex.Replace(Regex.Replace(_world.AnnotateWebText(_c.Name, raw, true), "\uE003[^\uE004]*\uE004", ""), "\uE000[^\uE001]*\uE001", ""), "\uE002", ""));
        Assert.Contains("(barkeep)", Here(Web())!);
        Assert.Contains("(scout)", Here(Web())!);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Dead_npc_mention_is_not_tappable_until_respawn(string lang)
    {
        Setup(lang);
        var barkeep = Npc("barkeep");
        var entity = _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" && e.Target == "barkeep");
        _world.State.LiveNpcs.Remove(barkeep);
        _world.State.DeadPlacements.Add(barkeep.PlacementId);
        _world.State.RespawnAt[barkeep.PlacementId] = _clock.NowMs + 1000;

        var dead = Web();
        var keeper = lang == "en" ? "keeper" : "老闆";
        Assert.Contains(keeper, Clean(dead));
        Assert.DoesNotContain(Links(dead), l => l.Ref == entity.Ref || l.Label.Contains(keeper, StringComparison.OrdinalIgnoreCase));
        Assert.Null(Here(dead));

        // An absent described NPC does not remove any other NPC from the list.
        Describe("Quiet room. The keeper is away.", "安靜的房間。酒館老闆不在。");
        var remaining = Here(Web())!;
        Assert.Contains("(scout)", remaining);
        Assert.DoesNotContain("(barkeep)", remaining);

        _clock.Advance(2000);
        _world.TickCombat();
        Describe("The keeper waits here.", "酒館老闆在這裡等待。");
        var alive = Web();
        var respawned = _world.BuildWebEntities(_c.Name).Single(e => e.Type == "npc" && e.Target == "barkeep");
        Assert.Contains(Links(alive), l => l.Ref == respawned.Ref);
        Assert.Contains("(scout)", Here(alive)!);
        Assert.DoesNotContain("(barkeep)", Here(alive)!);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Duplicate_npcs_keep_original_indexes_and_target_correctly(string lang)
    {
        Setup(lang);
        var first = Npc("barkeep");
        var placement = _world.State.LivePlacement[first.PlacementId];
        var second = new MonsterSpawn
        {
            PlacementId = "second-barkeep", TemplateId = "barkeep", Kind = "npc",
            Name = first.Name, ZhName = first.ZhName, Hp = 100, MaxHp = 100
        };
        _world.State.LiveNpcs.Add(second);
        _world.State.LivePlacement[second.PlacementId] = new NpcPlacement
        {
            Id = second.PlacementId, TemplateId = "barkeep", MapId = placement.MapId, X = placement.X, Y = placement.Y
        };
        Describe("The keeper waits here.", "酒館老闆在這裡等待。");

        var entities = _world.BuildWebEntities(_c.Name).Where(e => e.Type == "npc" && e.Target.Contains("barkeep")).ToList();
        Assert.Equal(2, entities.Count);
        var web = Web();
        AssertBalanced(web);
        var here = Here(web)!;
        Assert.DoesNotContain("(barkeep 1)", here);
        Assert.Contains("(barkeep 2)", here);
        Assert.Contains("(scout)", here);
        var secondEntity = entities.Single(e => e.Target == "2.barkeep");
        Assert.Contains(Links(web), l => l.Ref == secondEntity.Ref);
        Assert.True(_world.ExecuteWebEntity(_c.Name, secondEntity.Ref, "look", "", "").Ok);
        Assert.True(_world.ExecuteText(_c.Name, "look 2.barkeep").Ok);

        // Hide a middle or final entry as well.
        Describe("A scout sits at a table.", "斥候坐在桌旁。");
        here = Here(Web())!;
        Assert.Contains("(barkeep 1)", here);
        Assert.Contains("(barkeep 2)", here);
        Assert.DoesNotContain("(scout)", here);
        Assert.False(here.EndsWith(", "));

        var secondLabel = ColorMarkup.Strip(EntityLabel.Creature(second, lang, 2, 2));
        Describe(secondLabel + " waits here.", secondLabel + " 在這裡等待。");
        var plainHere = Here(Raw())!;
        Assert.Contains("(barkeep 1)", plainHere);
        Assert.DoesNotContain("(barkeep 2)", plainHere);
        AssertBalanced(Web());

        // A non-NPC entry is retained even if its text is mentioned.
        first.Kind = "monster";
        first.Name = "Strange Creature";
        first.ZhName = "奇怪生物";
        Describe("Strange Creature, barkeep, and scouts are here.", "奇怪生物、酒館老闆和斥候都在這裡。");
        Assert.Contains("(barkeep 1)", Here(Web())!);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Plain_output_deduplicates_only_explicit_labelled_names(string lang)
    {
        Setup(lang);
        var bark = Label(Npc("barkeep"));
        var scout = Label(Npc("scout"));
        Describe(bark + " waits near the scouts.", bark + " 在斥候附近等待。");
        var here = Here(Raw());
        Assert.NotNull(here);
        Assert.DoesNotContain("(barkeep)", here!);
        Assert.Contains("(scout)", here!);
        Assert.Null(Here(Web()));

        Describe(bark + " meets " + scout + ".", bark + " 遇見 " + scout + "。");
        Assert.Null(Here(Raw()));
        Assert.Null(Here(Web()));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Dungeon_hides_described_npcs_but_keeps_described_monsters(string lang)
    {
        Setup(lang, TownRoom.DungeonGate);
        Assert.True(_world.ExecuteText(_c.Name, "enter").Ok);
        var tile = _world.Map[_c.X, _c.Y];
        tile.Monsters.Clear();
        tile.Npcs.Clear();
        tile.Monsters.Add(new MonsterSpawn { PlacementId = "test-goblin", TemplateId = "goblin", Kind = "monster", Name = "Goblin", ZhName = "哥布林", Hp = 10, MaxHp = 10 });
        tile.Npcs.Add(new MonsterSpawn { PlacementId = "test-barkeep", TemplateId = "barkeep", Kind = "npc", Name = "Barkeep", ZhName = "酒館老闆", Hp = 10, MaxHp = 10 });
        tile.Npcs.Add(new MonsterSpawn { PlacementId = "test-scout", TemplateId = "scout", Kind = "npc", Name = "Scout", ZhName = "斥候", Hp = 10, MaxHp = 10 });

        var room = new RoomOverride
        {
            MapId = MapIds.Dungeon(1), X = _c.X, Y = _c.Y, Custom = true,
            Description = "A keeper watches a goblin.", ZhDescription = "酒館老闆看著一隻哥布林。"
        };
        _world.State.Content.Rooms.Insert(0, room);

        var web = Web();
        AssertBalanced(web);
        Assert.DoesNotContain("(barkeep)", Here(web)!);
        Assert.Contains("(scout)", Here(web)!);
        Assert.Contains(Clean(web).Split('\n'), l => (l.StartsWith("Monsters:") || l.StartsWith("怪物：")) && l.Contains("(goblin)"));

        tile.Npcs.RemoveAt(1);
        var hiddenAll = Web();
        Assert.Null(Here(hiddenAll));
        Assert.Contains("(goblin)", Clean(hiddenAll));

        // Unrelated messages containing an occupant-style line are unchanged.
        var unrelated = ColorMarkup.Wrap("title", "Notice") + "\nA keeper waves.\n" +
                        Loc.F(lang, "look.npcs", EntityLabel.Creature(tile.Npcs[0], lang, 1, 1));
        Assert.NotNull(Here(_world.AnnotateWebText(_c.Name, unrelated, true)));

        var combined = Raw();
        var combinedWeb = _world.AnnotateWebText(_c.Name, "Welcome.\n" + combined, true);
        Assert.StartsWith("Welcome.\n", Clean(combinedWeb));
        Assert.Null(Here(combinedWeb));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Names_only_in_room_title_or_exits_do_not_hide_npcs(string lang)
    {
        Setup(lang);
        Describe("Quiet tables fill the room.", "房間裡擺著安靜的桌子。");
        var room = _world.State.Content.Rooms.First(r => r.MapId == MapIds.Town && r.Room == "tavern");
        room.Name = "Barkeep";
        room.ZhName = "酒館老闆";
        room.Exits = "south (square), Barkeep";
        room.ZhExits = "南（廣場）、酒館老闆";
        Assert.Contains("(barkeep)", Here(Web())!);
    }

    private PlayContext Panel()
    {
        var context = _world.BuildPlayContext(_c.Name);
        _world.AttachWebEntities(_c.Name, context);
        return context;
    }

    private List<string> PanelButtons() => Panel().Entities
        .Where(e => !PanelHides(e))
        .Select(e => e.Kind + ":" + e.Id).ToList();

    private bool PanelHides(PlayEntity e) => Panel().DescribedNpcRefs.Contains(e.Ref);

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Panel_hides_only_entities_tappable_in_latest_room_output(string lang)
    {
        Setup(lang);
        var other = Character.CreateNew("Alice");
        _world.Join(other);
        other.Area = AreaKind.Town;
        other.TownRoom = TownRoom.Tavern;
        _world.ExecuteText(other.Name, "look");
        _world.State.TownGround[TownRoom.Tavern].Add(new Item
        {
            Name = "Pineapple", ZhName = "鳳梨", ShortId = "pineapple", Kind = ItemKind.Misc
        });

        Describe("The keeper, Alice, and a pineapple.", "酒館老闆、Alice 和鳳梨。");
        Web();
        var buttons = PanelButtons();
        Assert.DoesNotContain("npc:barkeep", buttons);
        Assert.DoesNotContain("npc:scout", buttons); // Listed as a tappable link on the Here line.
        Assert.DoesNotContain("player:Alice", buttons);
        Assert.DoesNotContain("item:pineapple", buttons);

        // The description link still opens the hidden NPC's actions.
        var context = Panel();
        var hidden = context.Entities.Single(e => e.Kind == "npc" && e.Id == "barkeep").Ref;
        Assert.Contains(hidden, context.DescribedNpcRefs);
        Assert.Contains(context.ContextEntities, e => e.Ref == hidden && e.Type == "npc" && e.Actions.Count > 0);
        Assert.True(_world.ExecuteWebEntity(_c.Name, hidden, "look", "", "").Ok);

        // Unrelated output does not replace the latest room description.
        _world.AnnotateWebText(_c.Name, ColorMarkup.Wrap("title", "A scout waves."), true);
        Assert.Equal(buttons, PanelButtons());

        _world.State.TownGround[TownRoom.Tavern].Add(new Item
        {
            Name = "Fresh Coin", ShortId = "freshcoin", Kind = ItemKind.Misc
        });
        Assert.Contains("item:freshcoin", PanelButtons());

        Describe("Nothing but quiet tables.", "只有安靜的桌子。");
        Assert.DoesNotContain("npc:barkeep", PanelButtons()); // Still based on the latest rendered description.
        Web();
        Assert.Empty(PanelButtons()); // The fresh look lists every entity in the log.

        var scoutBefore = Npc("scout");
        _world.State.LiveNpcs.Remove(scoutBefore);
        Web();
        Assert.DoesNotContain(PanelButtons(), b => b == "npc:scout");
        _world.State.LiveNpcs.Add(scoutBefore);
        Assert.Contains("npc:scout", PanelButtons());
        Web();
        Assert.DoesNotContain("npc:scout", PanelButtons());

        // The panel also tracks descriptions when plain output already removed every NPC.
        var bark = Label(Npc("barkeep"));
        var scout = Label(Npc("scout"));
        Describe(bark + " and " + scout + ".", bark + " 和 " + scout + "。");
        Web();
        Assert.DoesNotContain(PanelButtons(), b => b.StartsWith("npc:"));

        _c.TownRoom = TownRoom.Square;
        Assert.Empty(Panel().DescribedNpcRefs);
        Assert.Contains("npc:merchant", PanelButtons());
        Web();
        Assert.DoesNotContain("npc:merchant", PanelButtons());

        _c.TownRoom = TownRoom.Tavern;
        Assert.Contains("npc:barkeep", PanelButtons());
        Web();
        Assert.DoesNotContain("npc:barkeep", PanelButtons());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Panel_updates_when_described_npc_dies_and_respawns(string lang)
    {
        Setup(lang);
        Web();
        Assert.Empty(PanelButtons().Where(b => b.StartsWith("npc:")));

        var barkeep = Npc("barkeep");
        _world.State.LiveNpcs.Remove(barkeep);
        _world.State.DeadPlacements.Add(barkeep.PlacementId);
        _world.State.RespawnAt[barkeep.PlacementId] = _clock.NowMs + 1000;
        Assert.DoesNotContain("npc:barkeep", PanelButtons());
        Web();
        Assert.DoesNotContain("npc:barkeep", PanelButtons());

        _clock.Advance(2000);
        _world.TickCombat();

        // The old description did not link to the respawned NPC, so give it a button.
        Assert.Contains("npc:barkeep", PanelButtons());
        Assert.DoesNotContain("npc:scout", PanelButtons());

        Web();
        Assert.DoesNotContain("npc:barkeep", PanelButtons());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Panel_hides_dungeon_monsters_listed_as_tappable_links(string lang)
    {
        Setup(lang, TownRoom.DungeonGate);
        Assert.True(_world.ExecuteText(_c.Name, "enter").Ok);
        var tile = _world.Map[_c.X, _c.Y];
        tile.Monsters.Clear();
        tile.Npcs.Clear();
        tile.Monsters.Add(new MonsterSpawn { PlacementId = "panel-goblin", TemplateId = "goblin", Kind = "monster", Name = "Goblin", ZhName = "哥布林", Hp = 10, MaxHp = 10 });
        tile.Npcs.Add(new MonsterSpawn { PlacementId = "panel-barkeep", TemplateId = "barkeep", Kind = "npc", Name = "Barkeep", ZhName = "酒館老闆", Hp = 10, MaxHp = 10 });
        _world.State.Content.Rooms.Insert(0, new RoomOverride
        {
            MapId = MapIds.Dungeon(1), X = _c.X, Y = _c.Y, Custom = true,
            Description = "A keeper watches a goblin.", ZhDescription = "酒館老闆看著一隻哥布林。"
        });

        Web();
        var buttons = PanelButtons();
        Assert.DoesNotContain("monster:goblin", buttons);
        Assert.DoesNotContain("npc:barkeep", buttons);

        tile.Monsters.Add(new MonsterSpawn { PlacementId = "panel-slime", TemplateId = "slime", Kind = "monster", Name = "Slime", ZhName = "史萊姆", Hp = 10, MaxHp = 10 });
        tile.Npcs.Add(new MonsterSpawn { PlacementId = "panel-scout", TemplateId = "scout", Kind = "npc", Name = "Scout", ZhName = "斥候", Hp = 10, MaxHp = 10 });
        buttons = PanelButtons();
        Assert.Contains("monster:slime", buttons);
        Assert.Contains("npc:scout", buttons);

        Web();
        buttons = PanelButtons();
        Assert.DoesNotContain("monster:slime", buttons);
        Assert.DoesNotContain("npc:scout", buttons);

        tile.GroundItems.Add(new Item { Name = "Coin", ShortId = "coin", Kind = ItemKind.Misc });
        tile.Chests.Add(new Chest { Id = "chest" });
        Assert.Contains("item:coin", PanelButtons());
        Assert.Contains(PanelButtons(), b => b.StartsWith("chest:"));
        Web();
        Assert.DoesNotContain("item:coin", PanelButtons());
        Assert.DoesNotContain(PanelButtons(), b => b.StartsWith("chest:"));
    }
}
