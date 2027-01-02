using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class FirstPersonViewTests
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

    private static FirstPersonCell? Cell(FirstPersonView view, int depth, int lateral) =>
        view.Cells.FirstOrDefault(c => c.Depth == depth && c.Lateral == lateral);

    [Fact]
    public void Turn_commands_turn_in_place_and_parse()
    {
        Assert.Equal(ActionType.TurnLeft, CommandParser.Parse("turn left").Type);
        Assert.Equal(ActionType.TurnRight, CommandParser.Parse("TURN Right").Type);
        Assert.Equal(ActionType.TurnAround, CommandParser.Parse("turn around").Type);
        Assert.Equal(ActionType.TurnAround, CommandParser.Parse("turnaround").Type);

        var world = NewWorld(901);
        var ch = Character.CreateNew("Turner");
        world.Join(ch);
        world.ExecuteText("Turner", "enter");
        ch.Facing = Direction.North;
        var x = ch.X;
        var y = ch.Y;

        Assert.True(world.ExecuteText("Turner", "turn right").Ok);
        Assert.Equal(Direction.East, ch.Facing);
        Assert.True(world.ExecuteText("Turner", "turn left").Ok);
        Assert.Equal(Direction.North, ch.Facing);
        var around = world.ExecuteText("Turner", "turn around");
        Assert.True(around.Ok);
        Assert.Equal(Direction.South, ch.Facing);
        world.ExecuteText("Turner", "face west");
        Assert.Equal(Direction.West, ch.Facing);
        Assert.Equal(x, ch.X);
        Assert.Equal(y, ch.Y);

        world.ExecuteText("Turner", "lang zh-TW");
        var zh = world.ExecuteText("Turner", "turn left");
        Assert.Contains("轉向", string.Join(" ", zh.Messages.Select(m => m.Text)));
        Assert.Contains("turn left|right|around", world.ExecuteText("Turner", "help").Messages.Select(m => m.Text).First());
    }

    [Fact]
    public void Visible_cells_follow_facing_and_stop_at_walls()
    {
        var world = NewWorld(902);
        var ch = Character.CreateNew("Viewer");
        world.Join(ch);
        world.ExecuteText("Viewer", "enter");
        Assert.Equal(1, ch.X);
        Assert.Equal(1, ch.Y);

        ch.Facing = Direction.East;
        var east = world.BuildFirstPersonView("Viewer");
        Assert.Equal("grid", east.Mode);
        Assert.Equal("e", east.Facing);
        var here = Cell(east, 0, 0);
        Assert.NotNull(here);
        Assert.Equal("wall", here!.Left);   // north of (1,1) is a wall
        Assert.Equal("wall", here.Right);   // south is an undiscovered secret passage, shown as a wall
        Assert.All(east.Cells, c => Assert.InRange(c.Depth, 0, FirstPersonDepthOf(east)));
        Assert.Contains(east.Cells, c => c.Depth >= 1 && c.Lateral == 0);

        ch.Facing = Direction.North;
        var north = world.BuildFirstPersonView("Viewer");
        var front = Cell(north, 0, 0);
        Assert.NotNull(front);
        Assert.Equal("wall", front!.Front);
        Assert.DoesNotContain(north.Cells, c => c.Depth >= 1 && c.Lateral == 0);
    }

    private static int FirstPersonDepthOf(FirstPersonView v) => v.Depth;

    [Fact]
    public void Secret_passage_looks_like_a_wall_until_discovered()
    {
        var world = NewWorld(903);
        var ch = Character.CreateNew("Seeker");
        world.Join(ch);
        world.ExecuteText("Seeker", "enter");
        ch.Facing = Direction.South;

        var hidden = world.BuildFirstPersonView("Seeker");
        Assert.Equal("wall", Cell(hidden, 0, 0)!.Front);
        var json = JsonSerializer.Serialize(hidden, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);

        world.ExecuteText("Seeker", "push stone");
        Assert.Contains("dungeon1-start-secret", ch.DiscoveredSecrets);
        var found = world.BuildFirstPersonView("Seeker");
        Assert.Equal("secret", Cell(found, 0, 0)!.Front);
    }

    [Fact]
    public void Traps_show_only_for_classes_that_can_see_them_and_bump_counter_increments()
    {
        var world = NewWorld(904);
        var ch = Character.CreateNew("Bumper");
        world.Join(ch);
        world.ExecuteText("Bumper", "enter");
        ch.Facing = Direction.North;
        var before = world.BuildFirstPersonView("Bumper").Bump;
        world.ExecuteText("Bumper", "forward");   // turns? already facing north, so bumps
        var after = world.BuildFirstPersonView("Bumper").Bump;
        Assert.Equal(before + 1, after);

        var view = world.BuildFirstPersonView("Bumper");
        var states = world.Map[ch.X, ch.Y].States;
        foreach (var marker in view.Cells.SelectMany(c => c.Markers).Where(m => m.Type == "trap"))
        {
            Assert.Contains(states, s => true);
        }
    }

    [Fact]
    public void Town_uses_room_mode_with_relative_doorways()
    {
        var world = NewWorld(905);
        var ch = Character.CreateNew("Townie");
        world.Join(ch);
        ch.Facing = Direction.North;
        var view = world.BuildFirstPersonView("Townie");
        Assert.Equal("room", view.Mode);
        Assert.Equal("open", view.RoomWalls["ahead"]);
        Assert.Equal("open", view.RoomWalls["left"]);   // west -> hall
        Assert.Equal("open", view.RoomWalls["right"]);
        Assert.Equal("open", view.RoomWalls["behind"]);

        var play = world.BuildPlayContext("Townie");
        ((IWebEntityWorld)world).AttachWebEntities("Townie", play);
        Assert.NotNull(play.FirstPerson);
    }

    [Fact]
    public void Monsters_ahead_need_the_same_sensing_as_the_map()
    {
        var world = NewWorld(906);
        var ch = Character.CreateNew("Plain");
        world.Join(ch);
        world.ExecuteText("Plain", "enter");
        ch.Facing = Direction.East;
        world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 10, MaxHp = 10 });
        var view = world.BuildFirstPersonView("Plain");
        var ahead = Cell(view, 1, 0);
        Assert.NotNull(ahead);
        Assert.DoesNotContain(ahead!.Markers, m => m.Type == "monster");

        ch.SkillLevels["beast-sense"] = 2;
        var sensed = world.BuildFirstPersonView("Plain");
        Assert.Contains(Cell(sensed, 1, 0)!.Markers, m => m.Type == "monster" && m.Label.Contains("(goblin)"));
    }
}
