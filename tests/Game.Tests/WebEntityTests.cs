using System.Text.Json;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class WebEntityTests
{
    private readonly GameWorld _world;
    private readonly Character _c;
    private readonly Character _alice;

    public WebEntityTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(2027, new ManualGameClock());
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _c = Character.CreateNew("cc");
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        _world.ExecuteText(_c.Name, "enter");
        Assert.Equal(AreaKind.Dungeon, _c.Area);
        _world.ExecuteText(_c.Name, "godmode on");
        _alice = Character.CreateNew("Alice");
        _world.Join(_alice);
        _alice.Area = AreaKind.Dungeon;
        _alice.X = _c.X;
        _alice.Y = _c.Y;
        var t = Tile;
        t.Monsters.Clear();
        t.Npcs.Clear();
        t.Chests.Clear();
        t.Corpses.Clear();
        t.GroundItems.Clear();
    }

    private DungeonTile Tile => _world.Map[_c.X, _c.Y];

    private static Item MakeItem(string name, string id, ItemKind kind = ItemKind.Misc) =>
        new Item { Name = name, ShortId = id, Kind = kind, HealAmount = kind == ItemKind.Potion ? 12 : 0 };

    private void Populate()
    {
        var t = Tile;
        t.Monsters.Add(new MonsterSpawn { PlacementId = "rat-a", TemplateId = "rat", Name = "Rat", ZhName = "老鼠", Hp = 8, MaxHp = 10, Atk = 1 });
        t.Monsters.Add(new MonsterSpawn { PlacementId = "rat-b", TemplateId = "rat", Name = "Rat", ZhName = "老鼠", Hp = 6, MaxHp = 10, Atk = 1 });
        t.Chests.Add(new Chest { Id = "chest" });
        t.Chests.Add(new Chest { Id = "chest" });
        t.Corpses.Add(new Corpse { TemplateId = "rat", Name = "Rat", Gold = 2, Items = { MakeItem("Rat Tail", "tail") } });
        t.Corpses.Add(new Corpse { TemplateId = "rat", Name = "Rat", Gold = 3, Items = { MakeItem("Bone", "bone") } });
        t.GroundItems.Add(MakeItem("Copper Coin", "coin"));
        t.GroundItems.Add(MakeItem("Copper Coin", "coin"));
    }

    private List<WebEntity> Entities() => _world.BuildWebEntities(_c.Name);
    private WebEntity Named(WebEntity e) => Entities().Single(x => x.Ref == e.Ref);

    private CommandResult Do(WebEntity e, string action, string choice = "", string input = "") =>
        _world.ExecuteWebEntity(_c.Name, e.Ref, action, choice, input);

    private static string Text(CommandResult r) => string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));

    private static string StripWeb(string markup)
    {
        markup = Regex.Replace(markup, "\uE003[^\uE004]*\uE004", "");
        markup = Regex.Replace(markup, "\uE000[^\uE001]*\uE001", "");
        return markup.Replace("\uE002", "");
    }

    private static List<(string Type, string Ref, string Label)> Links(string markup)
    {
        return Regex.Matches(markup, "\uE000([^|]+)\\|([^\uE001]+)\uE001([^\uE002]*)\uE002")
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value, Regex.Replace(m.Groups[3].Value, "\x1b\\[[0-9;]*m", "")))
            .ToList();
    }

    private string LookText() => string.Join("\n", _world.ExecuteText(_c.Name, "look").Messages.Where(m => m.ActorName == _c.Name).Select(m => m.Text));

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Web_output_tags_each_entity_without_changing_text(string lang)
    {
        Populate();
        _c.Lang = lang;
        var text = LookText();
        var originalAnsi = ColorMarkup.ToAnsi(text, true);
        var marked = _world.AnnotateWebText(_c.Name, text, true);
        Assert.Equal(originalAnsi, StripWeb(marked));
        Assert.Equal(ColorMarkup.ToAnsi(text, false), StripWeb(_world.AnnotateWebText(_c.Name, text, false)));
        Assert.False(text.Contains("\uE000"));

        var links = Links(marked);
        var entities = Entities();
        foreach (var e in entities.Where(e => new[] { "monster", "chest", "corpse", "item" }.Contains(e.Type) &&
                                             !e.State.Contains("bag") && !e.State.Contains("背包") &&
                                             !e.State.Contains("equipped") && !e.State.Contains("已裝備")))
        {
            Assert.True(links.Any(l => l.Ref == e.Ref), $"Missing {e.Type} {e.Name} ({e.Ref})\n{marked}");
        }
        Assert.Contains(links, l => l.Type == "player" && l.Label == "Alice");
        Assert.Contains(links, l => l.Type == "exit");

        var monsters = entities.Where(e => e.Type == "monster").ToList();
        Assert.Equal(monsters.Select(m => m.Ref), links.Where(l => l.Type == "monster").Select(l => l.Ref).Distinct());
        Assert.Equal("kill 2.rat", monsters[1].Actions.Single(a => a.Id == "kill").Command);
    }

    [Fact]
    public void Actions_target_the_exact_duplicate_and_reject_stale_entities()
    {
        Populate();
        var first = Tile.GroundItems[0];
        var second = Tile.GroundItems[1];
        var coins = Entities().Where(e => e.Type == "item" && e.Name == "Copper Coin").ToList();
        Assert.Equal(2, coins.Count);
        Assert.Equal("get 2.coin", coins[1].Actions.Single(a => a.Id == "get").Command);
        var got = Do(coins[1], "get");
        Assert.True(got.Ok, Text(got));
        Assert.Contains(second, _c.Inventory);
        Assert.Contains(first, Tile.GroundItems);

        var stale = Do(coins[1], "eat");
        Assert.False(stale.Ok);

        // The same item remains the same entity after moving into the bag.
        Assert.Contains(Named(coins[1]).Actions, a => a.Id == "drop");
        Tile.GroundItems.Remove(first);
        Assert.False(Do(coins[0], "get").Ok);

        var rats = Entities().Where(e => e.Type == "monster").ToList();
        Assert.True(Do(rats[1], "look").Ok);
        Assert.Contains("HP 6/10", Text(Do(rats[1], "look")));
        Assert.True(Do(rats[1], "consider").Ok);
        Assert.True(Do(rats[1], "track").Ok);
        var kill = Do(rats[1], "kill");
        Assert.True(kill.Ok, Text(kill));
        var battle = _world.State.Battles[_world.GetPlayer(_c.Name)!.BattleId!];
        var target = battle.Units.Single(u => u.Id == battle.FindUnit(_c.Name)!.TargetId);
        Assert.Equal("rat-b", target.PlacementId);
        var cast = Named(rats[1]).Actions.SingleOrDefault(a => a.Id == "cast");
        Assert.NotNull(cast);
        var castResult = Do(rats[1], "cast", cast!.Choices[0].Id);
        Assert.True(castResult.Ok, Text(castResult));
    }

    [Fact]
    public void Chests_and_corpses_offer_actions_for_their_state()
    {
        Populate();
        var chests = Entities().Where(e => e.Type == "chest").ToList();
        Assert.DoesNotContain(chests[1].Actions, a => a.Id == "getall");
        var opened = Do(chests[1], "open");
        Assert.True(opened.Ok, Text(opened));
        Assert.False(Tile.Chests[0].Opened);
        Assert.True(Tile.Chests[1].Opened);

        Tile.Chests[1].Items.Clear();
        var gem = MakeItem("Ruby", "ruby");
        Tile.Chests[1].Items.Add(gem);
        var current = Named(chests[1]);
        Assert.DoesNotContain(current.Actions, a => a.Id == "open");
        var taken = Do(current, "getall");
        Assert.True(taken.Ok, Text(taken));
        Assert.Contains(gem, _c.Inventory);
        Assert.DoesNotContain(Named(chests[1]).Actions, a => a.Id == "getall");

        var corpses = Entities().Where(e => e.Type == "corpse").ToList();
        Assert.Contains("Bone", Text(Do(corpses[1], "search")));
        Assert.Contains("Bone", Text(Do(corpses[1], "look")));
        var loot = Do(corpses[1], "getall");
        Assert.True(loot.Ok, Text(loot));
        Assert.Empty(Tile.Corpses[1].Items);
        Assert.Single(Tile.Corpses[0].Items);
        Assert.Contains(_c.Inventory, i => i.ShortId == "bone");
    }

    [Fact]
    public void Inventory_and_player_actions_use_selected_entities()
    {
        Populate();
        var potion2 = _c.Inventory.Where(i => i.ShortId == "potion").ElementAt(1);
        var potion1 = _c.Inventory.First(i => i.ShortId == "potion");
        var bag = Entities().Where(e => e.Type == "item" && e.State.Contains("bag") && e.Name.Contains("Potion")).ToList();
        _c.Hp = 5;
        var used = Do(bag[1], "use");
        Assert.True(used.Ok, Text(used));
        Assert.DoesNotContain(potion2, _c.Inventory);
        Assert.Contains(potion1, _c.Inventory);

        var sword2 = MakeItem("Training Shortsword", "sword", ItemKind.Weapon);
        _c.Inventory.Add(sword2);
        var food = MakeItem("Guava", "guava", ItemKind.Food);
        _c.Inventory.Add(food);
        var inventory = _world.ExecuteText(_c.Name, "i");
        var marked = _world.AnnotateWebText(_c.Name, inventory.Messages[0].Text, true);
        Assert.Equal(2, Links(marked).Count(l => l.Type == "item" && l.Label.Contains("(sword")));

        var foodEntity = Entities().Single(e => e.Type == "item" && e.Actions.Any(a => a.Id == "eat"));
        Assert.True(Do(foodEntity, "eat").Ok);
        Assert.DoesNotContain(food, _c.Inventory);

        var sword = Entities().Last(e => e.Type == "item" && e.Actions.Any(a => a.Id == "equip"));
        var equipped = Do(sword, "equip");
        Assert.True(equipped.Ok, Text(equipped));
        Assert.Same(sword2, _c.Weapon);

        var alice = Entities().Single(e => e.Type == "player" && e.Name == "Alice");
        foreach (var id in new[] { "look", "profile", "tell", "invite", "give" })
            Assert.Contains(alice.Actions, a => a.Id == id);
        Assert.True(Do(alice, "profile").Ok);
        var tell = Do(alice, "tell", "", "Hello there");
        Assert.True(tell.Ok, Text(tell));
        Assert.Contains(tell.Messages, m => m.ActorName == "Alice" && m.Text.Contains("Hello there"));
        var give = alice.Actions.Single(a => a.Id == "give");
        var trade = Do(alice, "give", give.Choices[0].Id);
        Assert.True(trade.Ok, Text(trade));
        Assert.Contains(potion1, _alice.Inventory);
        Assert.True(Do(alice, "invite").Ok);

        _alice.X = _c.X + 1;
        Assert.False(Do(alice, "kill").Ok);
        Assert.False(Do(alice, "look").Ok);
    }

    [Fact]
    public void Town_npcs_and_prefixed_commands_work()
    {
        _world.ExecuteText(_c.Name, "leave");
        _c.Area = AreaKind.Town;
        _c.TownRoom = TownRoom.Tavern;
        _c.X = _c.X;
        _world.ExecuteText(_c.Name, "look");
        var npcs = Entities().Where(e => e.Type == "npc").ToList();
        var bark = npcs.First(e => e.Name.Contains("Barkeep"));
        foreach (var id in new[] { "look", "talk", "list", "buy", "kill" })
            Assert.Contains(bark.Actions, a => a.Id == id);
        Assert.True(Do(bark, "talk").Ok);
        Assert.True(Do(bark, "list").Ok);
        var buy = bark.Actions.Single(a => a.Id == "buy").Choices.First(a => a.Id == "buy:potion");
        var bought = Do(bark, "buy", buy.Id);
        Assert.True(bought.Ok, Text(bought));

        var coins = new[] { MakeItem("Copper Coin", "coin"), MakeItem("Copper Coin", "coin") };
        _c.Inventory.AddRange(coins);
        var dropped = _world.ExecuteText(_c.Name, "drop 2.coin");
        Assert.True(dropped.Ok, Text(dropped));
        Assert.Contains(coins[0], _c.Inventory);
        Assert.DoesNotContain(coins[1], _c.Inventory);

        var context = _world.BuildPlayContext(_c.Name);
        _world.AttachWebEntities(_c.Name, context);
        Assert.All(context.Entities.Where(e => e.Kind == "npc"), e => Assert.NotEmpty(e.Ref));
    }

    [Fact]
    public void Exits_and_walls_are_tappable()
    {
        var entrance = LookText();
        var marked = _world.AnnotateWebText(_c.Name, entrance, true);
        var exit = Links(marked).First(l => l.Type == "exit");
        Assert.Contains(Entities().Single(e => e.Ref == exit.Ref).Actions, a => a.Id == "go");

        var wall = Entities().First(e => e.Type == "wall");
        var wallText = _world.ExecuteText(_c.Name, "look wall " + wall.Target);
        var wallMarkup = _world.AnnotateWebText(_c.Name, wallText.Messages[0].Text, true);
        Assert.Contains(Links(wallMarkup), l => l.Type == "wall" && l.Ref == wall.Ref);
        Assert.True(Do(wall, "look").Ok);
    }

}
