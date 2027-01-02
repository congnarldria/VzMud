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
    [InlineData("n", TownRoom.Tavern, "leave")]
    [InlineData("w", TownRoom.Hall, "out")]
    [InlineData("s", TownRoom.Arena, "leave")]
    [InlineData("e|s", TownRoom.Tower, "leave")]
    public void Leave_returns_to_the_room_used_to_enter(string path, TownRoom inside, string command)
    {
        var (world, ch) = Start();
        Run(world, path.Split('|'));
        Assert.Equal(inside, ch.TownRoom);
        var origin = ch.BuildingEnteredFrom;
        Assert.NotNull(origin);

        var result = Run(world, command);
        Assert.True(result.Ok, Text(result));
        Assert.Equal(origin!.Value, ch.TownRoom);
        Assert.Null(world.BuildPlayContext("Visitor").Building);
    }

    [Fact]
    public void Leave_retraces_connected_buildings_without_bouncing_between_them()
    {
        var (world, ch) = Start();
        Run(world, "n", "e", "e");
        Assert.Equal(TownRoom.Stage, ch.TownRoom);
        Run(world, "leave");
        Assert.Equal(TownRoom.Temple, ch.TownRoom);
        Run(world, "leave");
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);
        Assert.Equal(TownRoom.Square, ch.BuildingEnteredFrom);
        Run(world, "leave");
        Assert.Equal(TownRoom.Square, ch.TownRoom);
    }

    [Fact]
    public void Leave_inside_a_multi_room_building_steps_toward_the_original_entrance()
    {
        var (world, ch) = Start();
        foreach (var room in world.Content.Rooms)
        {
            if (room.Room == "tavern" || room.Room == "temple" || room.Room == "stage")
                room.Building = "inn";
        }

        Run(world, "n", "e", "e");
        Assert.Equal(TownRoom.Stage, ch.TownRoom);
        Assert.Equal(TownRoom.Tavern, ch.BuildingEntrance);
        var view = world.BuildPlayContext("Visitor").Building!;
        Assert.Equal("Toward exit", view.Leave!.En);

        Run(world, "leave");
        Assert.Equal(TownRoom.Temple, ch.TownRoom);
        Run(world, "leave");
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);
        Assert.Equal("Leave", world.BuildPlayContext("Visitor").Building!.Leave!.En);
        Run(world, "leave");
        Assert.Equal(TownRoom.Square, ch.TownRoom);
    }

    [Fact]
    public void Leave_without_recorded_entry_uses_an_available_exit()
    {
        var (world, ch) = Start();
        ch.TownRoom = TownRoom.Temple;
        Run(world, "leave");
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);
    }

    [Fact]
    public void Leave_preserves_existing_commands_and_aliases()
    {
        Assert.Equal(ActionType.Quit, CommandParser.Parse("exit").Type);
        Assert.Equal(ActionType.PartyLeave, CommandParser.Parse("leave party").Type);
        Assert.Equal(ActionType.PartyLeave, CommandParser.Parse("party leave").Type);
        Assert.Equal(ActionType.LeaveDungeon, CommandParser.Parse("out").Type);
        Assert.Equal(ActionType.LeaveDungeon, CommandParser.Parse("leave").Type);

        var (world, ch) = Start();
        var outside = Run(world, "leave");
        Assert.False(outside.Ok);
        Assert.Equal(TownRoom.Square, ch.TownRoom);
        Assert.Contains("not inside a building", Text(outside));

        Run(world, "n");
        Run(world, "town");
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);

        Run(world, "leave", "e", "enter");
        Assert.Equal(AreaKind.Dungeon, ch.Area);
        Assert.Null(world.BuildPlayContext("Visitor").Building);
        Run(world, "leave");
        Assert.Equal(AreaKind.Town, ch.Area);
        Assert.Equal(TownRoom.DungeonGate, ch.TownRoom);
    }

    [Fact]
    public void Leave_help_and_messages_exist_in_both_languages()
    {
        var (world, ch) = Start();
        foreach (var topic in new[] { "help leave", "help out", "help movement" })
            Assert.Contains("leave", Text(Run(world, topic)));
        Assert.Contains("through the door you entered by", Text(Run(world, "help leave")));

        Run(world, "lang zh-TW");
        Assert.Contains("建築物", Text(Run(world, "help leave")));
        Assert.Contains("建築物", Text(Run(world, "help movement")));
        Assert.Contains("你不在建築物內", Text(Run(world, "leave")));
        Run(world, "n");
        Assert.Contains("你離開了建築", Text(Run(world, "out")));
    }

    [Fact]
    public void Tavern_buttons_reflect_rest_shop_food_and_npcs()
    {
        var (world, ch) = Start();
        Assert.Null(world.BuildPlayContext("Visitor").Building);
        Run(world, "e");
        Assert.Null(world.BuildPlayContext("Visitor").Building);
        Run(world, "w", "n");

        var b = world.BuildPlayContext("Visitor").Building;
        Assert.NotNull(b);
        var ids = b!.Actions.Select(a => a.Id).ToList();
        Assert.Contains("rest", ids);
        Assert.Contains("list", ids);
        Assert.Contains("buy", ids);
        Assert.Contains("talk-barkeep", ids);
        Assert.DoesNotContain("class", ids);
        Assert.DoesNotContain("challenge", ids);

        var food = b.Actions.Single(a => a.Id == "food");
        Assert.Contains(food.Choices, a => a.Command == "buy cabbage");
        Assert.DoesNotContain(food.Choices, a => a.Command.Contains("scroll"));
        Assert.Equal("shop", b.Actions.Single(a => a.Id == "buy").Panel);

        foreach (var a in b.Actions.SelectMany(a => new[] { a }.Concat(a.Choices)).Concat(new[] { b.Leave! }))
        {
            Assert.False(string.IsNullOrWhiteSpace(a.En));
            Assert.False(string.IsNullOrWhiteSpace(a.Zh));
            Assert.False(string.IsNullOrWhiteSpace(a.Usage));
            if (!string.IsNullOrEmpty(a.Command))
                Assert.NotEqual(ActionType.Unknown, CommandParser.Parse(a.Command).Type);
        }

        ch.Hp = 5;
        Assert.True(Run(world, b.Actions.Single(a => a.Id == "rest").Command).Ok);
        Assert.True(ch.Hp > 5);
        Assert.True(Run(world, "buy cabbage").Ok);
        Assert.Contains(world.BuildPlayContext("Visitor").Building!.Actions, a => a.Id == "sell" && a.Panel == "sell");
    }

    [Fact]
    public void Trainer_buttons_follow_skills_resources_and_present_npcs()
    {
        var (world, ch) = Start();
        Run(world, "w");
        var b = world.BuildPlayContext("Visitor").Building!;
        Assert.Contains(b.Actions, a => a.Id == "class" && a.Panel == "trainers");
        Assert.Contains(b.Actions, a => a.Command == "talk guildmaster");
        Assert.DoesNotContain(b.Actions, a => a.Id is "buy" or "rest" or "food" or "list");
        Assert.DoesNotContain(b.Actions, a => a.Id == "train");

        Assert.True(Run(world, "join guildmaster").Ok);
        ch.Exp = 100000;
        ch.Gold = 100000;
        ch.Level = 100;
        b = world.BuildPlayContext("Visitor").Building!;
        var train = Assert.Single(b.Actions, a => a.Id == "train");
        Assert.NotEmpty(train.Choices);
        Assert.True(Run(world, train.Choices[0].Command).Ok);
        Assert.Contains(b.Actions, a => a.Id == "class" && a.En.StartsWith("Promote"));

        world.Content.Rooms.Single(r => r.Room == "hall").Building = "";
        Assert.Null(world.BuildPlayContext("Visitor").Building);
        world.Content.Rooms.Single(r => r.Room == "hall").Building = "hall";

        ch.TownRoom = TownRoom.Temple;
        b = world.BuildPlayContext("Visitor").Building!;
        Assert.DoesNotContain(b.Actions, a => a.Id is "heal" or "rescue");
        Assert.Contains(b.Actions, a => a.Command.StartsWith("talk "));
    }

    [Fact]
    public void Arena_challenge_requires_another_available_player()
    {
        var (world, ch) = Start();
        Run(world, "s");
        Assert.DoesNotContain(world.BuildPlayContext("Visitor").Building!.Actions, a => a.Id == "challenge");

        var rival = Character.CreateNew("Rival");
        world.Join(rival);
        Assert.DoesNotContain(world.BuildPlayContext("Visitor").Building!.Actions, a => a.Id == "challenge");
        world.ExecuteText("Rival", "s");

        var challenge = Assert.Single(world.BuildPlayContext("Visitor").Building!.Actions, a => a.Id == "challenge");
        Assert.Equal("challenge Rival", Assert.Single(challenge.Choices).Command);
        Assert.True(Run(world, challenge.Choices[0].Command).Ok);

        var leave = Run(world, "leave");
        Assert.False(leave.Ok);
        Assert.Equal(TownRoom.Arena, ch.TownRoom);
        Assert.DoesNotContain("You leave the building.", Text(leave));
        Assert.DoesNotContain(world.BuildPlayContext("Visitor").Building!.Actions, a => a.Id == "challenge");
    }

    [Fact]
    public void Outdoor_alley_has_no_building_bar_unless_room_data_marks_it_as_a_building()
    {
        var (world, ch) = Start();
        Run(world, "s", "w");
        Assert.Equal(TownRoom.Alley, ch.TownRoom);
        Assert.Null(world.BuildPlayContext("Visitor").Building);

        world.Content.Rooms.Single(r => r.Room == "alley").Building = "guild";
        Assert.NotNull(world.BuildPlayContext("Visitor").Building);
        Run(world, "leave");
        Assert.Equal(TownRoom.Arena, ch.TownRoom);
    }
}
