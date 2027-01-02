using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class EnglishWordTargetingTests
{
    private readonly GameWorld _world;
    private readonly Character _c;

    public EnglishWordTargetingTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(4170, new ManualGameClock());
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _c = Character.CreateNew("Targeter");
        _c.Lang = "en";
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        _world.ExecuteText(_c.Name, "godmode on");
        _c.Weapon = null;
        _c.Armor = null;
        _c.Inventory.Clear();
        _c.Gold = 1000;
    }

    private DungeonTile Tile => _world.Map[_c.X, _c.Y];
    private MonsterSpawn Barkeep => _world.State.LiveNpcs.Single(n => n.TemplateId == "barkeep");

    private (bool Ok, string Text) Run(string command)
    {
        var r = _world.ExecuteText(_c.Name, command);
        var text = string.Join(Environment.NewLine, r.Messages.Where(m => m.ActorName == _c.Name).Select(m => ColorMarkup.Strip(m.Text)));
        return (r.Ok, text);
    }

    private void Tavern()
    {
        _c.Area = AreaKind.Town;
        _c.TownRoom = TownRoom.Tavern;
        Run("look");
        Barkeep.Name = "Old Barkeep Ren";
        var scout = _world.State.LiveNpcs.Single(n => n.TemplateId == "scout");
        scout.Name = "Quiet Watcher";
    }

    private void Dungeon()
    {
        Run("enter");
        Assert.Equal(AreaKind.Dungeon, _c.Area);
        var t = Tile;
        t.Monsters.Clear();
        t.Npcs.Clear();
        t.Chests.Clear();
        t.Corpses.Clear();
        t.GroundItems.Clear();
        t.GroundGold = 0;
    }

    private static MonsterSpawn Monster(string id, string name, string placement) =>
        new MonsterSpawn { TemplateId = id, Name = name, ZhName = "測試怪物", PlacementId = placement, Hp = 500, MaxHp = 500, Atk = 1, Aggressive = false };

    private static Item Thing(string id, string name, ItemKind kind = ItemKind.Misc) =>
        new Item { ShortId = id, Name = name, Kind = kind };

    [Theory]
    [InlineData("barkeep")]
    [InlineData("bar")]
    [InlineData("old")]
    [InlineData("o")]
    [InlineData("ren")]
    [InlineData("BARkEEP")]
    [InlineData("Re")]
    [InlineData("OLD barKEEP rEn")]
    [InlineData("barkeep ren")]
    public void Tavern_barkeep_matches_id_and_every_english_word(string argument)
    {
        Tavern();
        var match = TargetResolver.Resolve(new[] { Barkeep }, TargetResolver.MonsterIds, argument, "en");
        Assert.True(match.Success, argument);
        Assert.Same(Barkeep, match.Value);

        var npc = new[] { Barkeep };
        Assert.False(TargetResolver.Resolve(npc, TargetResolver.MonsterIds, "rkeeper", "en").Success);
        Assert.False(TargetResolver.MatchesAny(TargetResolver.MonsterIds(Barkeep), "酒館老闆"));

        var actual = Run("look " + argument);
        Assert.Contains("(barkeep)", actual.Text);
    }

    [Theory]
    [InlineData("off-duty-scout", "off-duty-scout")]
    [InlineData("off-duty", "off-duty-scout")]
    [InlineData("off", "off-duty-scout")]
    [InlineData("DU", "off-duty-scout")]
    [InlineData("scout", "off-duty-scout")]
    [InlineData("dust", "dust_old_coffer")]
    [InlineData("old", "dust_old_coffer")]
    [InlineData("COF", "dust_old_coffer")]
    public void Hyphen_and_underscore_parts_of_ids_match(string argument, string id)
    {
        Assert.True(TargetResolver.MatchesAny(TargetResolver.MonsterIds(new MonsterSpawn { TemplateId = id, Name = "Unknown" }), argument));
        Assert.True(TargetResolver.MatchesAny(TargetResolver.ItemIds(Thing(id, "Unknown")), argument));
        Assert.True(TargetResolver.MatchesAny(TargetResolver.ChestIds(new Chest { Id = id }), argument));
    }

    [Fact]
    public void Ordinals_count_all_word_matches_once_in_list_order()
    {
        var first = Monster("a1", "Silver Fox", "first");
        var none = Monster("a2", "Brown Bear", "second");
        var second = Monster("silver-wolf", "Silver Wolf", "third");
        var third = Monster("a3", "Ancient Silversmith", "fourth");
        var list = new List<MonsterSpawn> { first, none, second, third };

        Assert.Same(first, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "sil", "en").Value);
        Assert.Same(first, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "1.sil", "en").Value);
        Assert.Same(second, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "2.SIL", "en").Value);
        Assert.Same(third, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "3.silver", "en").Value);
        Assert.Equal(3, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "sil", "en").MatchCount);
        Assert.False(TargetResolver.Resolve(list, TargetResolver.MonsterIds, "4.sil", "en").Success);
        Assert.Same(second, TargetResolver.Resolve(list, TargetResolver.MonsterIds, "silver-wolf", "en").Value);
    }

    [Fact]
    public void Visible_modifiers_quality_chests_and_corpses_match_english_words()
    {
        var hidden = new MonsterSpawn { TemplateId = "x1", Name = "Shade", Modifiers = { new AppliedModifier { Id = "starving", Revealed = false } } };
        var wolf = new MonsterSpawn { TemplateId = "x2", Name = "Grey Wolf", Modifiers = { new AppliedModifier { Id = "feral", Revealed = true } } };
        Assert.Contains("Feral", ColorMarkup.Strip(EntityLabel.Creature(wolf, "en", 1, 1)));
        Assert.True(TargetResolver.MatchesAny(TargetResolver.MonsterIds(wolf), "FER"));
        Assert.False(TargetResolver.MatchesAny(TargetResolver.MonsterIds(hidden), "starv"));

        var sword = Thing("x3", "Curved Blade", ItemKind.Weapon);
        sword.QualityId = "fine";
        sword.Modifiers.Add(new AppliedModifier { Id = "feral", Revealed = true });
        Assert.True(TargetResolver.MatchesAny(TargetResolver.ItemIds(sword), "fine"));
        Assert.True(TargetResolver.MatchesAny(TargetResolver.ItemIds(sword), "feral"));

        var chest = new Chest { Id = "c1", Name = "Dusty Iron Coffer", Modifiers = { new AppliedModifier { Id = "feral", Revealed = true } } };
        foreach (var word in new[] { "c1", "dust", "iron", "cof", "feral" })
            Assert.True(TargetResolver.MatchesAny(TargetResolver.ChestIds(chest), word), word);

        var corpse = new Corpse { TemplateId = "c2", Name = "Mountain Troll" };
        foreach (var word in new[] { "c2", "mount", "tro", "corpse" })
            Assert.True(TargetResolver.MatchesAny(TargetResolver.CorpseIds(corpse), word), word);
    }

    [Fact]
    public void Town_commands_accept_english_word_prefixes()
    {
        Tavern();
        var talk = Run("talk REN");
        Assert.True(talk.Ok, talk.Text);
        Assert.Contains("Old Barkeep Ren", talk.Text);

        _world.Content.Foods.Feeding!.MinAcceptance = 1;
        _world.Content.Foods.Feeding.MaxAcceptance = 1;
        _world.Content.Foods.Feeding.RandomAllergyChance = 0;
        var mango = Thing("mango", "Sweet Yellow Peach", ItemKind.Food);
        _c.Inventory.Add(mango);
        var fed = Run("FEED ren YEL");
        Assert.True(fed.Ok, fed.Text);
        Assert.DoesNotContain(mango, _c.Inventory);
        Assert.Contains("(barkeep)", fed.Text);

        var bought = Run("buy FLAME");
        Assert.True(bought.Ok, bought.Text);
        Assert.Contains(_c.Inventory, i => i.ShortId == "scroll-flame");


        var sold = Thing("s1", "Antique Brass Kettle");
        _c.Inventory.Add(sold);
        var sell = Run("sell kettle");
        Assert.True(sell.Ok, sell.Text);
        Assert.Contains("(s1)", sell.Text);

        var alice = Character.CreateNew("Alice");
        _world.Join(alice);
        alice.Area = _c.Area;
        alice.TownRoom = _c.TownRoom;
        alice.TownMapId = _c.TownMapId;
        alice.X = _c.X;
        alice.Y = _c.Y;
        var one = Thing("g1", "Polished Marble Ornament");
        var two = Thing("g2", "Carved Marble Trinket");
        _c.Inventory.Add(one);
        _c.Inventory.Add(two);
        var give = Run("give 2.marb to ali");
        Assert.True(give.Ok, give.Text);
        Assert.Contains(two, alice.Inventory);
        Assert.Contains(one, _c.Inventory);

        var trade = Run("TRADE ALI orna");
        Assert.True(trade.Ok, trade.Text);
        Assert.Contains(one, alice.Inventory);
    }

    [Fact]
    public void Dungeon_commands_accept_english_word_prefixes()
    {
        Dungeon();
        var first = Monster("z1", "Crimson Jackal", "jackal-1");
        var second = Monster("off-duty-wraith", "Wandering Spirit", "jackal-2");
        second.Modifiers.Add(new AppliedModifier { Id = "feral", Revealed = true });
        Tile.Monsters.Add(first);
        Tile.Monsters.Add(second);

        var consider = Run("consider DUT");
        Assert.True(consider.Ok, consider.Text);
        Assert.Contains("(off-duty-wraith)", consider.Text);
        var track = Run("TRACK spir");
        Assert.True(track.Ok, track.Text);
        Assert.Contains("(off-duty-wraith)", track.Text);

        var groundA = Thing("i1", "Carved Obsidian Token");
        var groundB = Thing("black-stone_piece", "Unusual Object");
        Tile.GroundItems.Add(groundA);
        Tile.GroundItems.Add(groundB);
        var get = Run("get obsid");
        Assert.True(get.Ok, get.Text);
        Assert.Contains(groundA, _c.Inventory);
        get = Run("GET PIE");
        Assert.True(get.Ok, get.Text);
        Assert.Contains(groundB, _c.Inventory);

        var chest = new Chest { Id = "box1", Name = "Dusty Iron Coffer" };
        Tile.Chests.Add(chest);
        var open = Run("open COFF");
        Assert.True(open.Ok, open.Text);
        Assert.True(chest.Opened);
        var inChest = Thing("i2", "Golden Reliquary");
        chest.Items.Add(inChest);
        get = Run("get reliq from dusty");
        Assert.True(get.Ok, get.Text);
        Assert.Contains(inChest, _c.Inventory);

        var corpseItem = Thing("i3", "Green Scarab");
        Tile.Corpses.Add(new Corpse { TemplateId = "corpse-x", Name = "Mountain Troll", Items = { corpseItem } });
        get = Run("get scarab from mountain");
        Assert.True(get.Ok, get.Text);
        Assert.Contains(corpseItem, _c.Inventory);

        var kill = Run("kill FERAL");
        Assert.True(kill.Ok, kill.Text);
        var player = _world.GetPlayer(_c.Name)!;
        Assert.NotNull(player.BattleId);
        var battle = _world.State.Battles[player.BattleId!];
        var me = battle.FindUnit(_c.Name)!;
        Assert.Equal("jackal-2", battle.FindUnit(me.TargetId!)!.PlacementId);

        kill = Run("kill jack");
        Assert.True(kill.Ok, kill.Text);
        Assert.Equal("jackal-1", battle.FindUnit(me.TargetId!)!.PlacementId);

        _c.Mana = 100;
        var cast = Run("cast weaken DUTY");
        Assert.True(cast.Ok, cast.Text);
        var wraith = battle.Units.Single(u => u.PlacementId == "jackal-2");
        Assert.Contains(wraith.Statuses, s => s.Id == "weaken");
    }
}
