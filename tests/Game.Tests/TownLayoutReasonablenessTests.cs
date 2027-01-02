using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class TownLayoutReasonablenessTests
{
    private static string ContentDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (File.Exists(Path.Combine(candidate, "town-grid.json")))
                return candidate;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("content/town-grid.json");
    }

    private static GameWorld NewWorld(int seed = 2701)
    {
        var world = new GameWorld(seed, new ManualGameClock(), 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(ContentDir()).Load()));
        return world;
    }

    private static string Text(CommandResult r) =>
        ColorMarkup.Strip(string.Join("\n", r.Messages.Select(m => m.Text)));

    [Fact]
    public void Square_description_landmark_directions_match_the_grid()
    {
        var pack = new ContentFolderStore(ContentDir()).Load();
        var grid = pack.TownGrid!;
        var square = grid.Landmarks["square"];
        var rooms = pack.Rooms.First(r => r.MapId == "town" && r.Room == "square");

        Assert.Contains("tavern to the north", rooms.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dungeon gate", rooms.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("east", rooms.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("south", rooms.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("北方酒館", rooms.ZhDescription);
        Assert.Contains("往東", rooms.ZhDescription);
        Assert.Contains("南方", rooms.ZhDescription);

        Assert.True(grid.Landmarks["tavern"].OutsideY < square.Y, "tavern door should be north of the square");
        Assert.True(grid.Landmarks["gate"].X > square.X, "dungeon gate should be east of the square");
        Assert.True(grid.Landmarks["arena"].OutsideY > square.Y, "arena door should be south of the square");
        Assert.True(grid.Landmarks["hall"].OutsideX < square.X, "warriors hall door should be west of the square");

        var world = NewWorld(2704);
        var ch = Character.CreateNew("Scout");
        world.Join(ch);
        ch.X = 8;
        ch.Y = 9;
        world.ExecuteText("Scout", "look");
        var lookDoor = Text(world.ExecuteText("Scout", "look n"));
        Assert.Contains("Tavern", lookDoor);
    }

    [Fact]
    public void Building_doors_face_streets_and_interiors_match_footprints()
    {
        var pack = new ContentFolderStore(ContentDir()).Load();
        var town = AreaMap.BuildTownAndInteriors(pack.TownGrid!, out var interiors);
        var errors = TownGridValidator.Validate(pack.TownGrid!, town, interiors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void Street_tiles_are_not_titled_Town_Square_and_leave_returns_to_the_door()
    {
        var world = NewWorld(2702);
        var ch = Character.CreateNew("Mason");
        world.Join(ch);

        Assert.True(world.ExecuteText("Mason", "n").Ok);
        var look = Text(world.ExecuteText("Mason", "look"));
        Assert.DoesNotContain("[Town Square]", look);
        Assert.Contains("Market Plaza", look);

        ch.TownRoom = TownRoom.Tavern;
        world.ExecuteText("Mason", "look");
        var play = world.BuildPlayContext("Mason");
        Assert.NotNull(play.Building);
        Assert.Contains("Tavern", play.Building!.Name);
        Assert.NotNull(play.Building.Leave);

        Assert.True(world.ExecuteText("Mason", "go bakery").Ok);
        for (var i = 0; i < 30 && ch.TownMapId != "town:bakery"; i++) world.TickAuto();
        Assert.Equal("town:bakery", ch.TownMapId);
        var bakery = world.BuildPlayContext("Mason").Building;
        Assert.NotNull(bakery);
        Assert.Contains("Bakery", bakery!.Name);
        Assert.NotNull(bakery.Leave);
        Assert.True(world.ExecuteText("Mason", "leave").Ok);
        Assert.Equal(MapIds.Town, ch.TownMapId);
        Assert.Equal(7, ch.X);
        Assert.Equal(13, ch.Y);
    }

    [Fact]
    public void First_person_doors_stay_visible_and_orientation_payload_changes_with_facing()
    {
        var world = NewWorld(2703);
        var ch = Character.CreateNew("Looker");
        world.Join(ch);
        ch.X = 8;
        ch.Y = 9;
        ch.Facing = Direction.North;
        world.ExecuteText("Looker", "look");

        var north = world.BuildFirstPersonView("Looker");
        Assert.Equal("grid", north.Mode);
        Assert.Equal("n", north.Facing);
        Assert.Equal(8, north.X);
        Assert.Equal(9, north.Y);
        Assert.Equal("mountains", north.Skyline["n"]);
        Assert.Equal("dungeon-arch", north.Skyline["e"]);
        Assert.Equal("sun", north.Skyline["w"]);
        var here = north.Cells.Single(c => c.Depth == 0 && c.Lateral == 0);
        Assert.Equal("door-open", here.Front);
        Assert.Equal("tavern", here.FrontBuilding);

        world.ExecuteText("Looker", "face east");
        var east = world.BuildFirstPersonView("Looker");
        Assert.Equal("e", east.Facing);
        Assert.NotEqual(north.Facing, east.Facing);
        Assert.Contains(east.Landmarks, l => l.Id == "square" || l.Id == "gate" || l.Id == "tower");

        ch.X = 10;
        ch.Y = 11;
        ch.Facing = Direction.North;
        ch.TownMapId = MapIds.Town;
        world.ExecuteText("Looker", "look");
        var square = world.BuildFirstPersonView("Looker");
        Assert.Contains(square.Props, p => p.Type == "fountain" && p.Dx == 0 && p.Dy == 0);
        Assert.Contains(square.Props, p => p.Type == "stall" && p.Dx == -1);
        Assert.Contains(square.Props, p => p.Type == "noticeboard" && p.Dx == 1);
        Assert.Contains(square.Props, p => p.Type == "pigeons");
        var squareCell = square.Cells.Single(c => c.Depth == 0 && c.Lateral == 0);
        Assert.False(string.IsNullOrEmpty(squareCell.LeftFacade));
        Assert.False(string.IsNullOrEmpty(squareCell.RightFacade));
        Assert.True(squareCell.LeftFacadeSteps >= 1);
        Assert.True(squareCell.RightFacadeSteps >= 1);
        Assert.Contains(square.Cells.Single(c => c.Depth == 0 && c.Lateral == 0).Markers, m => m.Label.Contains("merchant"));
        Assert.Contains(square.Cells.Single(c => c.Depth == 0 && c.Lateral == 0).Markers, m => m.Label.Contains("pigeons"));
        Assert.Contains(square.Cells.Single(c => c.Depth == 0 && c.Lateral == 0).Markers, m => m.Label.Contains("adventurer"));

        ch.Area = AreaKind.Town;
        ch.TownRoom = TownRoom.DungeonGate;
        ch.TownMapId = MapIds.Town;
        ch.TownGridVersion = 0;
        world.ExecuteText("Looker", "look");
        Assert.Equal(23, ch.X);
        Assert.Equal(11, ch.Y);
        var down = world.ExecuteText("Looker", "d");
        Assert.True(down.Ok, Text(down));
        var dungeon = world.BuildFirstPersonView("Looker");
        Assert.Equal("dungeon", dungeon.SceneStyle);
        Assert.Equal("dripstone", dungeon.Skyline["n"]);
        Assert.Equal("torchglow", dungeon.Skyline["e"]);
    }

    [Fact]
    public void Town_descriptions_and_grid_text_stay_bilingual_and_avoid_forbidden_fruit()
    {
        var rawGrid = File.ReadAllText(Path.Combine(ContentDir(), "town-grid.json"));
        var rawRooms = File.ReadAllText(Path.Combine(ContentDir(), "rooms.json"));
        Assert.DoesNotContain("apple", rawGrid.Replace("pineapple", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("apple", rawRooms.Replace("pineapple", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);

        var pack = new ContentFolderStore(ContentDir()).Load();
        foreach (var lm in pack.TownGrid!.Landmarks.Values)
        {
            Assert.False(string.IsNullOrWhiteSpace(lm.Name));
            Assert.False(string.IsNullOrWhiteSpace(lm.ZhName));
        }
        foreach (var dist in pack.TownGrid.Districts.Values)
        {
            Assert.False(string.IsNullOrWhiteSpace(dist.Name));
            Assert.False(string.IsNullOrWhiteSpace(dist.ZhName));
        }
    }
}
