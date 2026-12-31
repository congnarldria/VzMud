using Game.Core;
using Game.Server;

namespace Game.Tests;

public class ChestTests
{
    [Fact]
    public void Look_lists_the_chest_with_its_english_id()
    {
        var world = EnterChestRoom(81);
        var look = Strip(world.ExecuteText("Ann", "look"));
        Assert.Contains("Dusty Chest (chest)", look);
        Assert.Contains("Chests:", look);
        Assert.DoesNotContain("chance", look);
        Assert.DoesNotContain("0.45", look);
    }

    [Fact]
    public void Look_examine_and_prefix_resolve_the_chest()
    {
        var world = EnterChestRoom(82);
        Assert.Contains("closed", Strip(world.ExecuteText("Ann", "look chest")));
        Assert.Contains("closed", Strip(world.ExecuteText("Ann", "l ch")));
        Assert.Contains("closed", Strip(world.ExecuteText("Ann", "examine chest")));
        Assert.Contains("Dusty Chest (chest)", Strip(world.ExecuteText("Ann", "examine c")));
    }

    [Fact]
    public void Open_lists_contents_in_the_chest_and_get_from_chest_works()
    {
        var world = EnterChestRoom(83);
        var opened = Strip(world.ExecuteText("Ann", "open chest"));
        Assert.Contains("You open", opened);
        var chest = world.Map[12, 1].Chests[0];
        Assert.True(chest.Opened);

        chest.Gold = 7;
        chest.Items.Clear();
        chest.Items.Add(new Item { Name = "Healing Potion", ShortId = "potion", Kind = ItemKind.Potion, HealAmount = 12, Depth = 1 });

        var look = Strip(world.ExecuteText("Ann", "look"));
        Assert.Contains("Dusty Chest (chest)", look);
        Assert.Contains("(open)", look);
        Assert.Contains("In the chest:", look);
        Assert.Contains("Healing Potion", look);

        var examined = Strip(world.ExecuteText("Ann", "look chest"));
        Assert.Contains("open", examined);
        Assert.Contains("Healing Potion", examined);

        var refused = world.ExecuteText("Ann", "get chest");
        Assert.Contains(refused.Messages, m => m.Text.Contains("too heavy") || m.Text.Contains("fixed"));

        var taken = Strip(world.ExecuteText("Ann", "get potion from chest"));
        Assert.Contains("Healing Potion", taken);
        Assert.Contains(world.GetPlayer("Ann")!.Character.Inventory, i => i.ShortId == "potion");

        var gold = Strip(world.ExecuteText("Ann", "get all from chest"));
        Assert.Contains("7 gold", gold);
        Assert.True(chest.IsEmpty);

        var emptyLook = Strip(world.ExecuteText("Ann", "look"));
        Assert.Contains("(empty)", emptyLook);
        Assert.Contains("already open", Strip(world.ExecuteText("Ann", "open chest")));
        Assert.Contains("empty", Strip(world.ExecuteText("Ann", "examine chest")));
    }

    [Fact]
    public void Get_all_in_the_room_also_takes_opened_chest_loot()
    {
        var world = EnterChestRoom(84);
        world.ExecuteText("Ann", "open chest");
        var chest = world.Map[12, 1].Chests[0];
        chest.Gold = 4;
        chest.Items.Clear();
        chest.Items.Add(new Item { Name = "Torn Rag", ShortId = "rag", Kind = ItemKind.Misc, Depth = 1 });

        var taken = Strip(world.ExecuteText("Ann", "get all"));
        Assert.Contains("Torn Rag", taken);
        Assert.Contains("4 gold", taken);
        Assert.True(chest.IsEmpty);
    }

    [Fact]
    public void Open_c_2_selects_the_second_chest()
    {
        var world = EnterChestRoom(85);
        world.Map[12, 1].Chests.Add(new Chest { Id = "chest" });
        var look = Strip(world.ExecuteText("Ann", "look"));
        Assert.Contains("Dusty Chest (chest 1)", look);
        Assert.Contains("Dusty Chest (chest 2)", look);

        world.ExecuteText("Ann", "open c 2");
        Assert.False(world.Map[12, 1].Chests[0].Opened);
        Assert.True(world.Map[12, 1].Chests[1].Opened);
        Assert.True(world.Map[12, 1].HasUnopenedChest);
    }

    [Fact]
    public void Closed_chest_refuses_get_from_chest()
    {
        var world = EnterChestRoom(86);
        var result = world.ExecuteText("Ann", "get all from chest");
        Assert.Contains(result.Messages, m => m.Text.Contains("closed"));
    }

    [Fact]
    public void Chest_refills_after_the_configured_time_and_map_keeps_C_while_unopened()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(87, clock, 1000);
        var pack = ContentPack.CreateBuiltIn();
        pack.World.ChestRespawnSeconds = 5;
        Assert.Null(world.ApplyContent(pack));
        PlaceOnChest(world);

        var player = world.GetPlayer("Ann")!;
        player.Character.X = 13;
        player.Character.Y = 1;
        world.ExecuteText("Ann", "look");
        Assert.Equal('C', MapGlyph(world, 12, 1));

        player.Character.X = 12;
        world.ExecuteText("Ann", "open chest");
        Assert.False(world.Map[12, 1].HasUnopenedChest);
        player.Character.X = 13;
        world.ExecuteText("Ann", "look");
        Assert.NotEqual('C', MapGlyph(world, 12, 1));

        clock.Advance(4_000);
        world.TickCombat();
        Assert.True(world.Map[12, 1].Chests[0].Opened);

        clock.Advance(2_000);
        world.TickCombat();
        Assert.False(world.Map[12, 1].Chests[0].Opened);
        Assert.True(world.Map[12, 1].HasUnopenedChest);
        player.Character.X = 12;
        Assert.Contains("Dusty Chest (chest)", Strip(world.ExecuteText("Ann", "look")));
        Assert.DoesNotContain("(empty)", Strip(world.ExecuteText("Ann", "look")));
        player.Character.X = 13;
        world.ExecuteText("Ann", "look");
        Assert.Equal('C', MapGlyph(world, 12, 1));
    }

    private static char MapGlyph(GameWorld world, int x, int y)
    {
        var map = Strip(world.ExecuteText("Ann", "map"));
        var rows = map.Split('\n').Where(line => line.StartsWith("#")).ToList();
        return rows[y][x];
    }

    [Fact]
    public void Zh_tw_look_shows_the_chinese_chest_name_and_english_id()
    {
        var world = EnterChestRoom(88);
        world.ExecuteText("Ann", "lang zh-TW");
        var look = Strip(world.ExecuteText("Ann", "look"));
        Assert.Contains("塵封的寶箱 (chest)", look);
    }

    [Fact]
    public void Help_look_and_examine_do_not_reveal_the_chest_table()
    {
        var world = EnterChestRoom(89);
        world.Admins.Add("Ann");
        var help = Strip(world.ExecuteText("Ann", "help"));
        Assert.DoesNotContain("chance", help);
        Assert.DoesNotContain("chestDrops", help);
        world.ExecuteText("Ann", "open chest");
        var look = Strip(world.ExecuteText("Ann", "look chest"));
        Assert.DoesNotContain("chance", look);
        Assert.DoesNotContain("0.45", look);
        var debug = Strip(world.ExecuteText("Ann", "debug drops"));
        Assert.Contains("chestRespawnSeconds", debug);
    }

    [Fact]
    public void World_json_hot_reload_changes_chest_refill_time()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-chest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var store = new ContentFolderStore(dir);
        store.SeedIfMissing(ContentPack.CreateBuiltIn());
        var world = new GameWorld(90);
        world.ContentStore = store;
        Assert.Null(world.ApplyContent(store.Load()));
        File.WriteAllText(Path.Combine(dir, "world.json"), "{ \"corpseDecaySeconds\": 180, \"defaultRespawnSeconds\": 60, \"chestRespawnSeconds\": 9 }");
        using var watcher = new ContentWatcher(store, world, _ => { });
        Assert.True(watcher.ReloadNow("test"));
        Assert.Equal(9, world.Content.ChestRespawnSeconds);
    }

    [Fact]
    public void Opening_rolls_hidden_loot_into_the_chest()
    {
        var world = EnterChestRoom(91);
        var pack = ContentPack.CreateBuiltIn();
        pack.World.ChestGoldChance = 1;
        pack.World.ChestGoldMin = 11;
        pack.World.ChestGoldMax = 11;
        pack.World.ChestDrops = new List<DropEntry>
        {
            new DropEntry { ItemId = "potion", Chance = 1, MinCount = 1, MaxCount = 1 }
        };
        Assert.Null(world.ApplyContent(pack));
        world.ExecuteText("Ann", "open chest");
        var chest = world.Map[12, 1].Chests[0];
        Assert.Equal(11, chest.Gold);
        Assert.Contains(chest.Items, i => i.ShortId == "potion");
        Assert.Empty(world.Map[12, 1].GroundItems);
        Assert.Equal(0, world.Map[12, 1].GroundGold);
    }

    private static GameWorld EnterChestRoom(int seed)
    {
        var world = new GameWorld(seed);
        PlaceOnChest(world);
        return world;
    }

    private static void PlaceOnChest(GameWorld world)
    {
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        var player = world.GetPlayer("Ann")!;
        player.Character.X = 12;
        player.Character.Y = 1;
        world.ExecuteText("Ann", "look");
    }

    private static string Strip(CommandResult result)
    {
        return ColorMarkup.Strip(string.Join("\n", result.Messages.Select(m => m.Text)));
    }
}
