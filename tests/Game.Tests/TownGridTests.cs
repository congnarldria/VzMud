using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class TownGridTests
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

    private static GameWorld NewWorld(int seed = 2601)
    {
        var world = new GameWorld(seed, new ManualGameClock(), 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(ContentDir()).Load()));
        return world;
    }

    private static string Text(CommandResult r) =>
        ColorMarkup.Strip(string.Join("\n", r.Messages.Select(m => m.Text)));

    [Fact]
    public void Town_grid_loads_from_content_and_passes_all_validation_checks()
    {
        var pack = new ContentFolderStore(ContentDir()).Load();
        Assert.NotNull(pack.TownGrid);
        Assert.Equal(24, pack.TownGrid.Width);
        Assert.Equal(24, pack.TownGrid.Height);
        Assert.Equal(24, pack.TownGrid.Rows.Count);
        Assert.True(pack.TownGrid.Districts.Count >= 7);
        Assert.True(pack.TownGrid.Interiors.Count >= 11);

        var town = AreaMap.BuildTownAndInteriors(pack.TownGrid, out var interiors);
        var errors = TownGridValidator.Validate(pack.TownGrid, town, interiors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));

        // Verify no forbidden word in town-grid.json
        var raw = File.ReadAllText(Path.Combine(ContentDir(), "town-grid.json"));
        Assert.DoesNotContain("apple", raw.Replace("pineapple", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void One_tile_movement_sets_facing_and_bumps_into_walls()
    {
        var world = NewWorld(2602);
        var ch = Character.CreateNew("Walker");
        world.Join(ch);
        Assert.Equal(MapIds.Town, ch.TownMapId);
        Assert.Equal(10, ch.X);
        Assert.Equal(11, ch.Y);

        var n = world.ExecuteText("Walker", "n");
        Assert.True(n.Ok);
        Assert.Equal(10, ch.X);
        Assert.Equal(10, ch.Y);
        Assert.Equal(Direction.North, ch.Facing);

        var e = world.ExecuteText("Walker", "e");
        Assert.True(e.Ok);
        Assert.Equal(11, ch.X);
        Assert.Equal(10, ch.Y);
        Assert.Equal(Direction.East, ch.Facing);

        // Walk west into tavern wall / perimeter wall -> bumps
        ch.X = 1;
        ch.Y = 1;
        var beforeBump = world.BuildFirstPersonView("Walker").Bump;
        var bump = world.ExecuteText("Walker", "w");
        Assert.False(bump.Ok);
        Assert.Equal(1, ch.X);
        Assert.Equal(1, ch.Y);
        Assert.Equal(beforeBump + 1, world.BuildFirstPersonView("Walker").Bump);
    }

    [Fact]
    public void Vertical_down_only_works_at_dungeon_gate_stairs()
    {
        var world = NewWorld(2603);
        var ch = Character.CreateNew("Delver");
        world.Join(ch);

        // Square no longer has stairs down
        var atSquare = world.ExecuteText("Delver", "d");
        Assert.False(atSquare.Ok);
        Assert.Equal(AreaKind.Town, ch.Area);

        // Dungeon Gate has stairs down
        ch.TownRoom = TownRoom.DungeonGate;
        world.ExecuteText("Delver", "look");
        var atGate = world.ExecuteText("Delver", "d");
        Assert.True(atGate.Ok);
        Assert.Equal(AreaKind.Dungeon, ch.Area);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Street_tiles_generate_concise_bilingual_descriptions_and_look_dir_describes_ahead(string lang)
    {
        var world = NewWorld(2604);
        var ch = Character.CreateNew("Scout");
        world.Join(ch);
        world.ExecuteText("Scout", "lang " + lang);

        // Step 2 tiles south of Square so Square is 2 steps north
        world.ExecuteText("Scout", "s");
        world.ExecuteText("Scout", "s");
        world.ExecuteText("Scout", "n"); // now facing north, 1 step south of Square
        var look = Text(world.ExecuteText("Scout", "look"));
        Assert.Contains(lang == "zh-TW" ? "城鎮廣場" : "Town Square", look);

        var lookN = Text(world.ExecuteText("Scout", "look n"));
        Assert.Contains(lang == "zh-TW" ? "城鎮廣場" : "Town Square", lookN);

        // Stand outside Tavern door (8,9) and look north
        ch.X = 8;
        ch.Y = 9;
        var lookDoor = Text(world.ExecuteText("Scout", "look n"));
        Assert.Contains(lang == "zh-TW" ? "旅人酒館" : "Tavern", lookDoor);
    }

    [Fact]
    public void Go_command_lists_destinations_and_autowalks_one_step_per_tick_and_stops_on_other_command()
    {
        var world = NewWorld(2605);
        var ch = Character.CreateNew("Traveler");
        world.Join(ch);

        // Bare 'go' lists destinations
        var list = Text(world.ExecuteText("Traveler", "go"));
        Assert.Contains("tavern", list, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("arena", list, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("smithy", list, StringComparison.OrdinalIgnoreCase);

        // Prefix match 'go tav' starts walking to Tavern (first step immediate, then 1 step per tick)
        var start = world.ExecuteText("Traveler", "go tav");
        Assert.True(start.Ok, Text(start));
        for (var i = 0; i < 20 && ch.TownMapId != "town:tavern"; i++)
        {
            world.TickAuto();
        }
        Assert.Equal("town:tavern", ch.TownMapId);
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);

        // Auto-walk from inside Tavern to Arena exits Tavern and walks to Arena
        var toArena = world.ExecuteText("Traveler", "walk arena");
        Assert.True(toArena.Ok, Text(toArena));
        for (var i = 0; i < 30 && ch.TownMapId != MapIds.Arena; i++)
        {
            world.TickAuto();
        }
        Assert.Equal(MapIds.Arena, ch.TownMapId);

        // Issuing another command cancels auto-walk
        world.ExecuteText("Traveler", "go temple");
        Assert.True(world.GetPlayer("Traveler")!.AutoWalkSteps.Count > 0);
        world.ExecuteText("Traveler", "look");
        Assert.Empty(world.GetPlayer("Traveler")!.AutoWalkSteps);
    }

    [Fact]
    public void Old_saves_migrate_to_corresponding_landmark_tiles_and_never_trap_players()
    {
        var world = NewWorld(2606);
        var legacy = Character.CreateNew("Legacy");
        legacy.Area = AreaKind.Town;
        legacy.TownRoom = TownRoom.Temple;
        legacy.TownMapId = "";
        legacy.TownGridVersion = 0;
        legacy.X = 3; // old 9x7 coords
        legacy.Y = 1;

        world.Join(legacy);
        Assert.Equal("town:temple", legacy.TownMapId);
        Assert.Equal(TownRoom.Temple, legacy.TownRoom);
        Assert.True(world.State.GetAreaMap(legacy.TownMapId)!.Walkable(legacy.X, legacy.Y));

        // Player forced onto a wall tile is snapped to nearest walkable tile on join
        var stuck = Character.CreateNew("Stuck");
        stuck.Area = AreaKind.Town;
        stuck.TownRoom = TownRoom.Square;
        stuck.TownMapId = MapIds.Town;
        stuck.TownGridVersion = 1;
        stuck.X = 0;
        stuck.Y = 0;
        world.Join(stuck);
        Assert.True(world.Town.Walkable(stuck.X, stuck.Y));
    }

    [Fact]
    public void Interior_enter_walk_and_leave_round_trip()
    {
        var world = NewWorld(2607);
        var ch = Character.CreateNew("Patron");
        world.Join(ch);

        // Walk to Tavern door at (8,9) and step north through door
        ch.X = 8;
        ch.Y = 9;
        var enter = world.ExecuteText("Patron", "n");
        Assert.True(enter.Ok, Text(enter));
        Assert.Equal("town:tavern", ch.TownMapId);
        Assert.Equal(Direction.North, ch.Facing);

        // Walk inside the 6x5 tavern
        Assert.True(world.ExecuteText("Patron", "n").Ok);
        Assert.True(world.ExecuteText("Patron", "e").Ok);

        // Leave from anywhere inside exits to (8,9) facing south
        var leave = world.ExecuteText("Patron", "leave");
        Assert.True(leave.Ok, Text(leave));
        Assert.Equal(MapIds.Town, ch.TownMapId);
        Assert.Equal(8, ch.X);
        Assert.Equal(9, ch.Y);
        Assert.Equal(Direction.South, ch.Facing);
    }

    [Fact]
    public void First_person_view_uses_grid_mode_for_both_streets_and_interiors()
    {
        var world = NewWorld(2608);
        var ch = Character.CreateNew("Viewer");
        world.Join(ch);

        var street = world.BuildFirstPersonView("Viewer");
        Assert.Equal("grid", street.Mode);
        Assert.Equal("city", street.SceneStyle);
        Assert.NotEmpty(street.Cells);
        Assert.NotEmpty(street.Scene);

        ch.TownRoom = TownRoom.Tavern;
        world.ExecuteText("Viewer", "look");
        var tavern = world.BuildFirstPersonView("Viewer");
        Assert.Equal("grid", tavern.Mode);
        Assert.Equal("interior", tavern.SceneStyle);
        Assert.NotEmpty(tavern.Cells);
    }
}
