using Game.Core;
using Game.Server;

namespace Game.Tests;

public class TownMapWallTests
{
    private static GameWorld NewWorld(bool content)
    {
        var world = new GameWorld(930, new ManualGameClock(), 1000);
        if (!content) return world;
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (File.Exists(Path.Combine(candidate, "world.json")))
            {
                Assert.Null(world.ApplyContent(new ContentFolderStore(candidate).Load()));
                return world;
            }
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("content");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Town_map_walls_and_doors_match_compass_exits(bool content)
    {
        var world = NewWorld(content);
        var ch = Character.CreateNew("Cartographer");
        world.Join(ch);

        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            ch.Area = AreaKind.Town;
            ch.TownRoom = room;
            world.ExecuteText("Cartographer", "look");

            var snap = world.BuildSnapshot("Cartographer");
            var exits = world.BuildPlayContext("Cartographer").Exits.Select(e => e.Dir).ToHashSet();
            var here = snap.Tiles.Single(t => t.X == snap.X && t.Y == snap.Y);

            Assert.Equal(!exits.Contains("n"), here.WallN);
            Assert.Equal(!exits.Contains("e"), here.WallE);
            Assert.Equal(!exits.Contains("s"), here.WallS);
            Assert.Equal(!exits.Contains("w"), here.WallW);
        }
    }

    [Fact]
    public void Town_and_dungeon_maps_both_use_real_tile_grids()
    {
        var world = NewWorld(true);
        var ch = Character.CreateNew("Mapper");
        world.Join(ch);

        var townSnap = world.BuildSnapshot("Mapper");
        Assert.Equal("town", townSnap.MapId);
        Assert.Equal(24, townSnap.Width);
        Assert.Equal(24, townSnap.Height);

        world.ExecuteText("Mapper", "enter");
        var dungeonSnap = world.BuildSnapshot("Mapper");
        Assert.Equal("dungeon:1", dungeonSnap.MapId);
        Assert.Equal(world.Map.Width, dungeonSnap.Width);
    }
}
