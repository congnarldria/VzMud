using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class TownMapWallTests
{
    private static GameWorld NewWorld(bool content)
    {
        var world = new GameWorld(924, new ManualGameClock(), 1000);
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

    private static string Look(GameWorld world) =>
        ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Visitor", "look").Messages.Select(m => m.Text)));
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Town_map_walls_and_vertical_markers_match_compass_exits(bool content)
    {
        var world = NewWorld(content);
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);

        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            ch.Area = AreaKind.Town;
            ch.TownRoom = room;
            var snap = world.BuildSnapshot("Visitor");
            world.AttachWebTownMap("Visitor", snap);
            var map = Assert.IsType<WebTownMap>(snap.TownMap);
            var tile = Assert.Single(map.Tiles, t => t.X == map.X && t.Y == map.Y);
            var exits = world.BuildPlayContext("Visitor").Exits.Select(e => e.Dir).ToArray();

            Assert.Equal("room", tile.TownRole);
            AssertEdges(tile, exits);
            Assert.Equal(exits.Where(d => d == "u" || d == "d"), tile.TownVertical);

            // Each displayed exit leads into a path or directly into the connected room.
            foreach (var dir in exits.Where(d => d == "n" || d == "e" || d == "s" || d == "w"))
            {
                var (dx, dy) = dir switch
                {
                    "n" => (0, -1),
                    "e" => (1, 0),
                    "s" => (0, 1),
                    _ => (-1, 0)
                };
                var neighbor = Assert.Single(map.Tiles, t => t.X == tile.X + dx && t.Y == tile.Y + dy);
                Assert.True(neighbor.TownRole == "path" || neighbor.TownRole == "room");
                if (neighbor.TownRole == "path")
                {
                    var opposite = dir switch { "n" => "s", "s" => "n", "e" => "w", _ => "e" };
                    Assert.Contains(opposite, neighbor.TownPath.Split(','));
                }
            }

            Assert.DoesNotContain(map.Tiles, t => t.TownRole == "room" && !t.Explored);
            Assert.All(map.Tiles.Where(t => t.TownRole == "path"), t => Assert.False(string.IsNullOrEmpty(t.TownPath)));
        }

        // Viewed from the starting square, every remembered room still uses its own exits.
        ch.TownRoom = TownRoom.Square;
        var all = world.BuildSnapshot("Visitor");
        world.AttachWebTownMap("Visitor", all);
        var display = all.TownMap!;
        Assert.Equal(Enum.GetValues(typeof(TownRoom)).Length, display.Tiles.Count(t => t.TownRole == "room"));

        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            ch.TownRoom = room;
            var expected = world.BuildPlayContext("Visitor").Exits.Select(e => e.Dir).ToArray();
            var here = world.BuildSnapshot("Visitor");
            world.AttachWebTownMap("Visitor", here);
            var shown = display.Tiles.Single(t => t.X == here.TownMap!.X && t.Y == here.TownMap.Y);
            AssertEdges(shown, expected);
            Assert.Equal(expected.Where(d => d == "u" || d == "d"), shown.TownVertical);
        }
    }

    [Fact]
    public void Town_display_preserves_original_snapshot_visibility_and_dungeon_map()
    {
        var world = NewWorld(true);
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);
        var snap = world.BuildSnapshot("Visitor");
        var original = snap.Tiles.Select(t => (t.X, t.Y, t.Explored, t.Visible, t.Kind, t.EdgeN, t.EdgeS, t.EdgeE, t.EdgeW)).ToArray();
        world.AttachWebTownMap("Visitor", snap);

        Assert.Equal(original, snap.Tiles.Select(t => (t.X, t.Y, t.Explored, t.Visible, t.Kind, t.EdgeN, t.EdgeS, t.EdgeE, t.EdgeW)).ToArray());
        Assert.DoesNotContain(snap.TownMap!.Tiles, t => t.TownRole == "room" && t.Kind == "arena");
        Assert.Contains(snap.TownMap.Tiles, t => t.TownRole == "space");

        Assert.True(world.ExecuteText("Visitor", "d").Ok);
        var dungeon = world.BuildSnapshot("Visitor");
        world.AttachWebTownMap("Visitor", dungeon);
        Assert.Null(dungeon.TownMap);
        Assert.All(dungeon.Tiles, t => Assert.Equal("", t.TownRole));
    }

    private static void AssertEdges(MinimapTile tile, string[] exits)
    {
        Assert.Equal(!exits.Contains("n"), tile.WallN);
        Assert.Equal(!exits.Contains("e"), tile.WallE);
        Assert.Equal(!exits.Contains("s"), tile.WallS);
        Assert.Equal(!exits.Contains("w"), tile.WallW);
        Assert.Equal(exits.Contains("n") ? "open" : "wall", tile.EdgeN);
        Assert.Equal(exits.Contains("e") ? "open" : "wall", tile.EdgeE);
        Assert.Equal(exits.Contains("s") ? "open" : "wall", tile.EdgeS);
        Assert.Equal(exits.Contains("w") ? "open" : "wall", tile.EdgeW);
    }
}
