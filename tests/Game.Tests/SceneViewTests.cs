using Game.Core;
using Game.Server;

namespace Game.Tests;

public class SceneViewTests
{
    private static string RepoContentDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
                return candidate;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("Could not locate repo content/ directory.");
    }

    private static GameWorld NewWorld(int seed)
    {
        var world = new GameWorld(seed, new ManualGameClock(), 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));
        return world;
    }

    [Theory]
    [InlineData("", "square")]
    [InlineData("north", "tavern")]
    [InlineData("east", "gate")]
    [InlineData("south", "arena")]
    [InlineData("west", "hall")]
    public void Every_reachable_town_room_has_scene_props(string move, string room)
    {
        var world = NewWorld(1201);
        var ch = Character.CreateNew("Seer");
        world.Join(ch);
        if (move.Length > 0) world.ExecuteText("Seer", move);
        var view = world.BuildFirstPersonView("Seer");
        Assert.Equal("room", view.Mode);
        Assert.NotEmpty(view.Scene);
        Assert.False(string.IsNullOrEmpty(view.SceneStyle));
        Assert.Equal("town:" + room, view.SceneKey);
    }

    [Fact]
    public void All_town_rooms_including_lodge_and_stage_have_authored_props()
    {
        var pack = new ContentFolderStore(RepoContentDir()).Load();
        foreach (var key in new[] { "square", "tavern", "gate", "arena", "hall", "tower", "alley", "temple", "lodge", "stage" })
        {
            var room = pack.Rooms.FirstOrDefault(r => r.MapId == "town" && r.Room == key);
            Assert.True(room?.Scene != null && room.Scene.Count > 0, "missing scene for " + key);
            Assert.NotEmpty(GameWorld.NormalizeSceneProps(room!.Scene));
        }
        Assert.Contains(pack.Rooms, r => r.MapId == "arena" && r.Scene != null && r.Scene.Count > 0);
    }

    [Fact]
    public void Town_square_scene_matches_its_description()
    {
        var world = NewWorld(1202);
        var ch = Character.CreateNew("Seer");
        world.Join(ch);
        var view = world.BuildFirstPersonView("Seer");
        Assert.Equal("city", view.SceneStyle);
        var types = view.Scene.Select(p => p.Type).ToList();
        Assert.Contains("fountain", types);
        Assert.Contains("stall", types);
        Assert.Contains("noticeboard", types);
        Assert.Contains("pigeons", types);
    }

    [Fact]
    public void Unknown_prop_types_are_ignored_and_bad_positions_fall_back()
    {
        var props = GameWorld.NormalizeSceneProps(new List<SceneProp>
        {
            new SceneProp { Type = "fountain", Pos = "center" },
            new SceneProp { Type = "dragon-spaceship", Pos = "ahead" },
            new SceneProp { Type = "", Pos = "left" },
            new SceneProp { Type = "Barrel", Pos = "somewhere", Color = "not-a-color" },
        });
        Assert.Equal(2, props.Count);
        Assert.Equal("fountain", props[0].Type);
        Assert.Equal("barrel", props[1].Type);
        Assert.Equal("ahead", props[1].Pos);
        Assert.Equal("", props[1].Color);
        Assert.Empty(GameWorld.NormalizeSceneProps(null));
    }

    [Fact]
    public void Scene_seed_is_stable_per_room()
    {
        var world = NewWorld(1203);
        var ch = Character.CreateNew("Seer");
        world.Join(ch);
        var a = world.BuildFirstPersonView("Seer").SceneSeed;
        world.ExecuteText("Seer", "north");
        world.ExecuteText("Seer", "south");
        var b = world.BuildFirstPersonView("Seer").SceneSeed;
        Assert.Equal(a, b);
    }

    [Fact]
    public void Dungeon_tiles_get_keyword_scenery()
    {
        var world = NewWorld(1204);
        var ch = Character.CreateNew("Delver");
        world.Join(ch);
        world.ExecuteText("Delver", "enter");
        var view = world.BuildFirstPersonView("Delver");
        Assert.Equal("grid", view.Mode);
        Assert.Equal("dungeon", view.SceneStyle);
        Assert.NotEmpty(view.Scene);
        Assert.All(view.Scene, p => Assert.Contains(p.Type, GameWorld.KnownSceneProps));
    }

    [Fact]
    public void Inside_buildings_facing_turns_and_relative_exits_follow_facing()
    {
        var world = NewWorld(1205);
        var ch = Character.CreateNew("Guest");
        world.Join(ch);
        world.ExecuteText("Guest", "north"); // enter the tavern heading north
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);
        Assert.Equal(Direction.North, ch.Facing);

        var view = world.BuildFirstPersonView("Guest");
        Assert.Equal("n", view.Facing);
        Assert.Equal("s", view.RelativeExits["behind"]);
        Assert.Equal("e", view.RelativeExits["right"]);
        Assert.False(view.RelativeExits.ContainsKey("ahead"));
        Assert.Equal("open", view.RoomWalls["behind"]);

        world.ExecuteText("Guest", "turn around");
        Assert.Equal(Direction.South, ch.Facing);
        view = world.BuildFirstPersonView("Guest");
        Assert.Equal("s", view.RelativeExits["ahead"]);
        Assert.Equal("open", view.RoomWalls["ahead"]);
        Assert.Equal("e", view.RelativeExits["left"]);

        world.ExecuteText("Guest", "turn left");
        Assert.Equal(Direction.East, ch.Facing);
        view = world.BuildFirstPersonView("Guest");
        Assert.Equal("e", view.RelativeExits["ahead"]);
        Assert.Equal("s", view.RelativeExits["right"]);

        world.ExecuteText("Guest", "forward"); // east exit leads to the temple
        Assert.Equal(TownRoom.Temple, ch.TownRoom);
        Assert.Equal(Direction.East, ch.Facing);
        view = world.BuildFirstPersonView("Guest");
        Assert.Equal("w", view.RelativeExits["behind"]);
        Assert.Equal("e", view.RelativeExits["ahead"]);
    }

}
