using Game.Core;
using Game.Server;

namespace Game.Tests;

public class MapTests
{
    [Fact]
    public void Town_map_shows_explored_tiles_and_hides_the_rest()
    {
        var world = new GameWorld(41);
        world.Join(Character.CreateNew("Towny"));

        var map = world.ExecuteText("Towny", "map");
        var text = Assert.Single(map.Messages, m => m.Text.Contains("[Minimap town]")).Text;
        Assert.Contains("Ssquare", text);
        Assert.DoesNotContain("[Minimap dungeon", text);

        var player = world.GetPlayer("Towny")!;
        Assert.Equal("town", world.BuildSnapshot("Towny").MapId);
        Assert.Contains(MapIds.ExploreKey(MapIds.Town, 1, 3), player.Explored);
        Assert.DoesNotContain(MapIds.ExploreKey(MapIds.Town, 5, 3), player.Explored);

        world.ExecuteText("Towny", "e");
        var gate = world.ExecuteText("Towny", "map");
        Assert.Contains(gate.Messages, m => m.Text.Contains("[Minimap town]"));
        Assert.Contains(MapIds.ExploreKey(MapIds.Town, 5, 3), world.GetPlayer("Towny")!.Explored);
    }

    [Fact]
    public void Arena_and_dungeon_use_their_own_maps()
    {
        var world = new GameWorld(42);
        world.Join(Character.CreateNew("Walker"));

        world.ExecuteText("Walker", "s");
        var arena = world.ExecuteText("Walker", "map");
        Assert.Contains(arena.Messages, m => m.Text.Contains("[Minimap arena]"));
        Assert.Equal(MapIds.Arena, world.BuildSnapshot("Walker").MapId);

        world.ExecuteText("Walker", "n");
        world.ExecuteText("Walker", "enter");
        var dungeon = world.ExecuteText("Walker", "map");
        Assert.Contains(dungeon.Messages, m => m.Text.Contains("[Minimap dungeon:1]"));
        var snap = world.BuildSnapshot("Walker");
        Assert.Equal("dungeon:1", snap.MapId);
        Assert.Equal(world.Map.Width, snap.Width);
        Assert.Contains(snap.Tiles, t => t.Explored);
        Assert.Contains(snap.Tiles, t => !t.Explored && t.Kind == "unknown");
    }

    [Fact]
    public void Explored_tiles_are_stored_per_map_and_do_not_collide()
    {
        var world = new GameWorld(43);
        var character = Character.CreateNew("Saver");
        world.Join(character);
        world.ExecuteText("Saver", "n");
        world.ExecuteText("Saver", "s");
        world.ExecuteText("Saver", "enter");
        world.ExecuteText("Saver", "map");

        var exported = world.ExportCharacter("Saver")!;
        Assert.Contains(exported.ExploredKeys, k => k.StartsWith("town|"));
        Assert.Contains(exported.ExploredKeys, k => k.StartsWith("dungeon:1|"));
        Assert.DoesNotContain(exported.ExploredKeys, k => MapIds.IsBareTileKey(k));
        Assert.Contains("town|1,1", exported.ExploredKeys);
        Assert.Contains("dungeon:1|1,1", exported.ExploredKeys);

        world.Leave("Saver");
        var again = new GameWorld(44);
        again.Join(exported);
        again.ExecuteText("Saver", "leave");
        var town = again.ExecuteText("Saver", "map");
        Assert.Contains(town.Messages, m => m.Text.Contains("[Minimap town]"));
        Assert.Contains("town|1,1", again.GetPlayer("Saver")!.Explored);
        Assert.Contains("dungeon:1|1,1", again.GetPlayer("Saver")!.Explored);
    }

    [Fact]
    public void Old_bare_explored_keys_migrate_to_dungeon_floor_one()
    {
        var character = Character.CreateNew("Old");
        character.Area = AreaKind.Dungeon;
        character.X = 1;
        character.Y = 1;
        character.ExploredKeys = new List<string> { "1,1", "2,1", "3,1" };

        var world = new GameWorld(45);
        world.Join(character);

        Assert.DoesNotContain(character.ExploredKeys, k => MapIds.IsBareTileKey(k));
        Assert.Contains("dungeon:1|1,1", character.ExploredKeys);
        Assert.Contains("dungeon:1|2,1", character.ExploredKeys);
        Assert.Contains("dungeon:1|3,1", character.ExploredKeys);
        Assert.DoesNotContain(character.ExploredKeys, k => k.StartsWith("town|") && k.EndsWith("|3,1"));

        var map = world.ExecuteText("Old", "map");
        Assert.Contains(map.Messages, m => m.Text.Contains("[Minimap dungeon:1]"));
        var snap = world.BuildSnapshot("Old");
        Assert.Equal("dungeon:1", snap.MapId);
        Assert.Contains(snap.Tiles, t => t.X == 3 && t.Y == 1 && t.Explored);
    }

    [Fact]
    public void Account_store_round_trip_keeps_per_map_explored_keys()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mudrpg-map-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var store = new AccountStore(dir);
        Character created;
        string message;
        Assert.True(store.TryLoginOrRegister("Mapper", "pass-m", out created, out message));

        var world = new GameWorld(46);
        world.Join(created);
        world.ExecuteText("Mapper", "n");
        var exported = world.ExportCharacter("Mapper")!;
        store.SaveCharacter(exported);

        Character loaded;
        Assert.True(store.TryLoginOrRegister("Mapper", "pass-m", out loaded, out message));
        Assert.Contains(loaded.ExploredKeys, k => k.StartsWith("town|"));
        Assert.DoesNotContain(loaded.ExploredKeys, k => MapIds.IsBareTileKey(k));

        var again = new GameWorld(47);
        again.Join(loaded);
        var map = again.ExecuteText("Mapper", "map");
        Assert.Contains(map.Messages, m => m.Text.Contains("[Minimap town]"));
        Assert.Contains(again.GetPlayer("Mapper")!.Explored, k => k.StartsWith("town|"));
    }

    [Fact]
    public void Town_snapshot_includes_map_id_and_hides_unexplored_tiles()
    {
        var world = new GameWorld(48);
        world.Join(Character.CreateNew("Snap"));
        var snap = world.BuildSnapshot("Snap");
        Assert.Equal("town", snap.MapId);
        Assert.Equal("town", snap.Area);
        Assert.Equal(world.Town.Width, snap.Width);
        Assert.Equal(world.Town.Height, snap.Height);
        Assert.Contains(snap.Tiles, t => t.X == 1 && t.Y == 3 && t.Explored && t.Kind == "square");
        Assert.Contains(snap.Tiles, t => !t.Explored && t.Kind == "unknown");
    }
}
