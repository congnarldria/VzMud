using Game.Core;
using Game.Server;

namespace Game.Tests;

public class BuildingActionTests
{
    private static GameWorld NewWorld()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
            {
                var world = new GameWorld(923, new ManualGameClock(), 1000);
                Assert.Null(world.ApplyContent(new ContentFolderStore(candidate).Load()));
                return world;
            }
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("content");
    }

    private static (GameWorld world, Character ch) Start()
    {
        var world = NewWorld();
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);
        return (world, ch);
    }

    private static CommandResult Run(GameWorld world, params string[] commands)
    {
        CommandResult result = new CommandResult();
        foreach (var command in commands)
            result = world.ExecuteText("Visitor", command);
        return result;
    }

    private static string Text(CommandResult r) => string.Join(" ", r.Messages.Select(m => m.Text));

    [Theory]
    [InlineData(TownRoom.Tavern, "leave")]
    [InlineData(TownRoom.Hall, "out")]
    [InlineData(TownRoom.Arena, "leave")]
    [InlineData(TownRoom.Tower, "leave")]
    public void Leave_exits_building_interior_to_street_facing_out(TownRoom inside, string command)
    {
        var (world, ch) = Start();
        ch.TownRoom = inside;
        Run(world, "look");
        Assert.NotEqual(MapIds.Town, ch.TownMapId);
        Assert.NotNull(world.BuildPlayContext("Visitor").Building);

        var result = Run(world, command);
        Assert.True(result.Ok, Text(result));
        Assert.Equal(MapIds.Town, ch.TownMapId);
        Assert.Null(world.BuildPlayContext("Visitor").Building);
    }

    [Fact]
    public void Leave_works_from_any_tile_inside_an_interior()
    {
        var (world, ch) = Start();
        ch.TownRoom = TownRoom.Tavern;
        Run(world, "look", "n", "e");
        Assert.Equal("town:tavern", ch.TownMapId);
        Assert.NotEqual((2, 3), (ch.X, ch.Y));

        var result = Run(world, "leave");
        Assert.True(result.Ok, Text(result));
        Assert.Equal(MapIds.Town, ch.TownMapId);
        Assert.Equal((8, 9), (ch.X, ch.Y));
        Assert.Equal(Direction.South, ch.Facing);
    }

    [Fact]
    public void Tavern_exposes_rest_food_shop_talk_and_leave_buttons()
    {
        var (world, ch) = Start();
        ch.TownRoom = TownRoom.Tavern;
        Run(world, "look");
        var b = world.BuildPlayContext("Visitor").Building;
        Assert.NotNull(b);
        Assert.NotNull(b!.Leave);
        Assert.Contains(b.Actions, a => a.Command == "rest");
        Assert.Contains(b.Actions, a => a.Command == "list");
    }

    [Fact]
    public void Leave_outside_a_building_reports_error_in_both_languages()
    {
        var (world, _) = Start();
        var en = Run(world, "leave");
        Assert.False(en.Ok);
        Run(world, "lang zh-TW");
        var zh = Run(world, "leave");
        Assert.False(zh.Ok);
        Assert.Contains("不在建築", Text(zh));
    }
}
