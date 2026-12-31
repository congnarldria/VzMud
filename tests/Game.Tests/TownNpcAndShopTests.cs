using System.Text.Json;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class TownNpcAndShopTests : IDisposable
{
    private readonly ClassCatalog _previous = ClassCatalogLive.Current;
    private readonly ManualGameClock _clock = new ManualGameClock();
    private readonly GameWorld _world;
    private readonly Character _admin;
    private readonly Character _other;

    public TownNpcAndShopTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(717, _clock, 1000);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _admin = Character.CreateNew("Admin");
        _other = Character.CreateNew("Other");
        _world.Admins.Add(_admin.Name);
        _world.Join(_admin);
        _world.Join(_other);
        Move(TownRoom.Tavern);
    }

    public void Dispose() => ClassCatalogLive.Set(_previous);

    private CommandResult Run(string c) => _world.ExecuteText(_admin.Name, c);
    private static string Text(CommandResult r) => string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));
    private void Move(TownRoom room)
    {
        _admin.Area = AreaKind.Town;
        _admin.TownRoom = room;
        Run("look");
    }

    [Fact]
    public void Every_described_person_or_creature_has_an_entity_in_both_languages()
    {
        var errors = DescriptionValidator.Validate(_world.Content);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        var defaults = DescriptionValidator.Validate(ContentPack.CreateBuiltIn());
        Assert.True(defaults.Count == 0, string.Join("\n", defaults));
    }

    [Fact]
    public void Description_validation_flags_missing_entities_in_each_language()
    {
        var room = _world.Content.Rooms.First(r => r.Room == "gate");
        room.Description = "A guard stands beside the gate.";
        room.ZhDescription = "一名商人站在門邊。";
        _world.Content.World.Ambient["dungeon"].Add(new BilingualText { En = "An explorer waits.", Zh = "有人在等待。" });
        var errors = DescriptionValidator.Validate(_world.Content);
        Assert.Contains(errors, e => e.Contains("room town:gate [en]") && e.Contains("guard"));
        Assert.Contains(errors, e => e.Contains("room town:gate [zh-TW]") && e.Contains("商人"));
        Assert.Contains(errors, e => e.Contains("ambient dungeon") && e.Contains("[en]"));
        Assert.Contains(errors, e => e.Contains("ambient dungeon") && e.Contains("[zh-TW]"));
    }

    [Fact]
    public void Town_npcs_are_visible_lookable_and_peaceful_until_provoked()
    {
        var expected = new Dictionary<TownRoom, string[]>
        {
            [TownRoom.Tavern] = new[] { "barkeep", "scout" },
            [TownRoom.Square] = new[] { "merchant", "adventurer", "pigeons" },
            [TownRoom.Arena] = new[] { "spectator", "duelist" },
            [TownRoom.Hall] = new[] { "guildmaster" },
            [TownRoom.Tower] = new[] { "archmage" },
            [TownRoom.Alley] = new[] { "roguemaster", "shadow-figure" },
            [TownRoom.Temple] = new[] { "highpriest" },
            [TownRoom.Lodge] = new[] { "rangermaster" },
            [TownRoom.Stage] = new[] { "bardmaster", "traveler" }
        };

        foreach (var pair in expected)
        {
            Move(pair.Key);
            foreach (var id in pair.Value)
            {
                _admin.Lang = "en";
                Assert.Contains("(" + id + ")", Text(Run("look")));
                var template = _world.Content.FindTemplate(id)!;
                var npc = _world.State.LiveNpcs.Single(n => n.TemplateId == id);
                Assert.False(npc.Aggressive);
                Assert.True(template.Provokable);
                Assert.True(template.RespawnSeconds > 0);
                Assert.Contains(template.Description, Text(Run("look " + id)));
                Assert.True(Run("talk " + id).Ok, id);
                _admin.Lang = "zh-TW";
                Assert.Contains(template.ZhDescription, Text(Run("look " + id)));
                Assert.DoesNotMatch(@"\d", Text(Run("look " + id)));
            }
        }

        for (var i = 0; i < 4; i++)
        {
            _clock.Advance(1800);
            _world.TickCombat();
        }
        Assert.Empty(_world.State.Battles);
    }

    [Fact]
    public void Provoked_barkeep_opens_a_rift_against_a_god_mode_admin()
    {
        Assert.True(Run("godmode on").Ok);
        var started = Run("kill barkeep");
        var id = _world.GetPlayer(_admin.Name)!.BattleId;
        Assert.True(id != null, Text(started));
        var battle = _world.State.Battles[id!];
        var foes = battle.Units.Where(u => u.IsMonster).ToList();
        Assert.Equal("barkeep", Assert.Single(foes).TemplateId);
        Assert.Null(_world.GetTownRift(TownRoom.Tavern));
        Assert.DoesNotContain("HP " , Text(Run("look barkeep")));

        for (var i = 0; i < 6 && _world.GetTownRift(TownRoom.Tavern) == null; i++)
        {
            _clock.Advance(1000);
            foreach (var u in battle.Units)
                u.NextAttackMs = u.IsMonster ? (i % 2 == 0 ? _clock.NowMs : long.MaxValue) : long.MaxValue;
            _world.TickCombat();
        }

        Assert.NotNull(_world.GetTownRift(TownRoom.Tavern));
        Assert.Contains("Barkeep", Text(Run("riftinfo")));
    }

    [Fact]
    public void Killing_one_npc_preserves_other_entities_and_npc_respawns()
    {
        Assert.True(Run("godmode on").Ok);
        Assert.True(Run("spawn slime 1").Ok);
        var started = Run("kill barkeep");
        var id = _world.GetPlayer(_admin.Name)!.BattleId;
        Assert.True(id != null, Text(started));
        var battle = _world.State.Battles[id!];
        var npc = battle.Units.Single(u => u.IsMonster);
        _admin.Level = 90;
        _admin.BaseAtk = 200;
        npc.Hp = 1;
        npc.Def = 0;
        _clock.Advance(1000);
        foreach (var u in battle.Units)
            u.NextAttackMs = u.OwnerPlayerName == _admin.Name ? _clock.NowMs : long.MaxValue;
        battle.FindUnit(_admin.Name)!.TargetId = npc.Id;
        var killed = _world.TickCombat();
        Assert.DoesNotContain(_world.State.LiveNpcs, n => n.TemplateId == "barkeep");
        Assert.Contains(_world.State.LiveNpcs, n => n.TemplateId == "scout");
        Assert.Single(_world.TownMonsterRooms[TownRoom.Tavern].Monsters);
        Assert.True(_world.GetPlayer(_admin.Name)!.BattleId == null, Text(killed));

        // Content reloads must not bring a dead town NPC back early.
        Assert.Null(_world.ApplyContent(_world.Content));
        Assert.DoesNotContain(_world.State.LiveNpcs, n => n.TemplateId == "barkeep");

        _clock.Advance(119000);
        _world.TickCombat();
        Assert.DoesNotContain(_world.State.LiveNpcs, n => n.TemplateId == "barkeep");
        _clock.Advance(2000);
        _world.TickCombat();
        var back = Assert.Single(_world.State.LiveNpcs, n => n.TemplateId == "barkeep");
        Assert.Equal(back.MaxHp, back.Hp);
    }

    [Fact]
    public void Town_and_dungeon_maps_show_all_present_entities()
    {
        Assert.True(Run("spawn skeleton 1").Ok);
        _world.TownMonsterRooms[TownRoom.Tavern].Chests.Add(new Chest { Id = "chest" });
        _other.Area = AreaKind.Town;
        _other.TownRoom = TownRoom.Tavern;
        _world.ExecuteText(_other.Name, "look");

        Move(TownRoom.Square);
        var snap = _world.BuildSnapshot(_admin.Name);
        var tavern = snap.Tiles.Single(t => t.X == 1 && t.Y == 1);
        Assert.Equal(2, tavern.NpcCount);
        Assert.Equal(1, tavern.MonsterCount);
        Assert.True(tavern.HasMonster);
        Assert.True(tavern.HasChest);
        Assert.Equal(1, tavern.PlayerCount);

        var raw = string.Join("\n", Run("map").Messages.Select(m => m.Text));
        var map = ColorMarkup.Strip(raw);
        Assert.Contains("(barkeep)", map);
        Assert.Contains("(scout)", map);
        Assert.Contains("(skeleton)", map);
        Assert.Contains("(chest)", map);
        Assert.Contains("Other", map);
        Assert.Contains(ColorMarkup.Wrap("map.npc", "N"), raw);

        Move(TownRoom.Tavern);
        snap = _world.BuildSnapshot(_admin.Name);
        Assert.Contains(snap.Entities, e => e.EntityType == "monster" && e.Id == "skeleton");
        Assert.Contains(snap.Entities, e => e.EntityType == "npc" && e.Id == "barkeep");
        Assert.Contains(snap.Entities, e => e.EntityType == "chest");
        Assert.Contains(_world.BuildPlayContext(_admin.Name).Entities, e => e.Kind == "chest");
        Assert.Contains("(chest)", Text(Run("look")));

        Run("s");
        var enter = Run("enter");
        if (_admin.Area != AreaKind.Dungeon) enter = Run("d");
        Assert.True(_admin.Area == AreaKind.Dungeon, Text(enter));
        var tile = _world.Map[_admin.X, _admin.Y];
        var npcTemplate = new NpcPlacement { Id = "dungeon-npc", TemplateId = "barkeep", MapId = MapIds.Dungeon(1), X = _admin.X, Y = _admin.Y };
        tile.Npcs.Add(_world.Content.Spawn(npcTemplate, 1));
        tile.Monsters.Add(_world.Content.Spawn(new NpcPlacement { Id = "dungeon-goblin", TemplateId = "goblin", MapId = MapIds.Dungeon(1), X = _admin.X, Y = _admin.Y }, 1));
        tile.Chests.Add(new Chest { Id = "chest" });
        var dungeon = _world.BuildSnapshot(_admin.Name).Tiles.Single(t => t.X == _admin.X && t.Y == _admin.Y);
        Assert.True(dungeon.NpcCount >= 1);
        Assert.True(dungeon.MonsterCount >= 1);
        Assert.True(dungeon.ChestCount >= 1);
        var dm = Text(Run("map"));
        Assert.Contains("(barkeep)", dm);
        Assert.Contains("(goblin)", dm);
        Assert.Contains("(chest)", dm);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Shop_list_and_web_panel_return_the_same_items(string lang)
    {
        _admin.Lang = lang;
        var panel = _world.BuildPlayContext(_admin.Name);
        var raw = string.Join("\n", Run("list").Messages.Select(m => m.Text));
        var lines = ColorMarkup.Strip(raw).Split('\n').Skip(1).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        Assert.Equal(_world.Content.Shop.Count, panel.Shop.Count);
        Assert.Equal(_world.Content.Shop.Select(s => s.ItemId), panel.Shop.Select(s => s.Id));
        Assert.Equal(panel.Shop.Count, lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var good = panel.Shop[i];
            var expected = good.Name + "  " + Loc.F(lang, "sell.gold", good.Price);
            Assert.Equal(expected, lines[i]);
            Assert.Contains("(" + good.Id + ")", good.Name);
            Assert.Contains("\u001b[", good.Markup);
        }

        Assert.Contains(panel.Shop, g => g.Id == "scroll-upgrade-weapon");
        Assert.Contains(panel.Shop, g => g.Id == "scroll-flame");

        // Reloading changed content must change both views in the same way.
        _world.Content.Shop.Reverse();
        _world.Content.Shop.RemoveAt(0);
        Assert.Null(_world.ApplyContent(_world.Content));
        panel = _world.BuildPlayContext(_admin.Name);
        Assert.Equal(_world.Content.Shop.Select(s => s.ItemId), panel.Shop.Select(s => s.Id));
        lines = Text(Run("list")).Split('\n').Skip(1).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        Assert.Equal(panel.Shop.Select(s => s.Name + "  " + Loc.F(lang, "sell.gold", s.Price)), lines);
    }

    [Fact]
    public void Chinese_shop_purchase_and_use_messages_use_localized_item_names()
    {
        _admin.Lang = "zh-TW";
        _admin.Gold = 5000;
        _admin.Inventory.Clear();
        foreach (var entry in _world.Content.Shop)
        {
            var result = Run("buy " + entry.ItemId);
            Assert.True(result.Ok, entry.ItemId + ": " + Text(result));
            var text = Text(result);
            Assert.Contains("(" + entry.ItemId + ")", text);
            Assert.Matches(@"[\u4e00-\u9fff]", text);
            var template = _world.Content.FindItem(entry.ItemId)!;
            Assert.DoesNotContain(template.Name, text);
        }

        _admin.Hp = 1;
        var used = Text(Run("use potion"));
        Assert.Contains("藥水(potion)", used);
        Assert.DoesNotContain("Potion", used);

        var fruit = Run("eat pineapple");
        Assert.True(fruit.Ok, Text(fruit));
        Assert.Contains("鳳梨(pineapple)", Text(fruit));

        var sword = Text(Run("drop warrior-greatsword"));
        Assert.Contains("先鋒巨劍", sword);
        Assert.Contains("(warrior-greatsword)", sword);

        _admin.Lang = "en";
        Assert.Contains("Potion(potion)", Text(Run("buy potion")));

        _admin.Lang = "zh-TW";
        _world.Content.Shop.Clear();
        Assert.Null(_world.ApplyContent(_world.Content));
        var fallback = Assert.Single(_world.BuildPlayContext(_admin.Name).Shop);
        Assert.Contains("(potion)", fallback.Name);
        Assert.Contains(fallback.Name, Text(Run("list")));
    }

    [Fact]
    public void Selling_gives_gold_and_requires_confirmation_for_valuable_items()
    {
        _admin.Inventory.Clear();
        _admin.Gold = 100;
        var rag = LootGenerator.FromTemplate(_world.Content.FindItem("rag")!, 1);
        _admin.Inventory.Add(rag);
        var initial = _world.BuildPlayContext(_admin.Name);
        var offer = Assert.Single(initial.Sell);
        Assert.True(offer.Price > 0);
        Assert.Contains(initial.Inventory, i => i.Actions.Any(a => a.Id == "sell" && a.Command == offer.Command));

        var sold = Run(offer.Command);
        Assert.True(sold.Ok, Text(sold));
        Assert.Equal(100 + offer.Price, _admin.Gold);
        Assert.Empty(_admin.Inventory);

        var sword = LootGenerator.FromTemplate(_world.Content.FindItem("warrior-greatsword")!, 1);
        _admin.Inventory.Add(sword);
        var normal = Assert.Single(_world.BuildPlayContext(_admin.Name).Sell).Price;
        sword.QualityId = "fine";
        var quality = Assert.Single(_world.BuildPlayContext(_admin.Name).Sell).Price;
        sword.UpgradeLevel = 2;
        var upgraded = Assert.Single(_world.BuildPlayContext(_admin.Name).Sell).Price;
        sword.Anomaly = true;
        var anomaly = Assert.Single(_world.BuildPlayContext(_admin.Name).Sell).Price;
        Assert.True(quality > normal, quality + " <= " + normal);
        Assert.True(upgraded > quality);
        Assert.True(anomaly > upgraded);

        var gold = _admin.Gold;
        var ask = Run("sell warrior-greatsword");
        Assert.True(ask.Ok, Text(ask));
        Assert.Contains("sell confirm", Text(ask));
        Assert.Contains(sword, _admin.Inventory);
        Assert.Equal(gold, _admin.Gold);

        Run("sell cancel");
        Assert.False(Run("sell confirm").Ok);
        Assert.Contains(sword, _admin.Inventory);

        _admin.Lang = "zh-TW";
        Assert.Contains("確定", Text(Run("sell warrior-greatsword")));
        var confirmed = Run("sell confirm");
        Assert.True(confirmed.Ok, Text(confirmed));
        Assert.Contains("先鋒巨劍", Text(confirmed));
        Assert.DoesNotContain(sword, _admin.Inventory);
        Assert.Equal(gold + anomaly, _admin.Gold);
    }

    [Fact]
    public void Equipped_items_and_items_outside_shops_cannot_be_sold()
    {
        _admin.Inventory.Clear();
        var sword = LootGenerator.FromTemplate(_world.Content.FindItem("sword")!, 1);
        _admin.Weapon = sword;
        Assert.False(Run("sell sword").Ok);
        Assert.False(Run("sell #" + sword.Id).Ok);
        Assert.Same(sword, _admin.Weapon);

        var potion = LootGenerator.FromTemplate(_world.Content.FindItem("potion")!, 1);
        _admin.Inventory.Add(potion);
        Move(TownRoom.Square);
        var gold = _admin.Gold;
        Assert.False(Run("sell potion").Ok);
        Assert.Equal(gold, _admin.Gold);
        Assert.Contains(potion, _admin.Inventory);
        var panel = _world.BuildPlayContext(_admin.Name);
        Assert.Empty(panel.Sell);
        Assert.DoesNotContain(panel.Inventory.SelectMany(i => i.Actions), a => a.Id == "sell");
    }
}
