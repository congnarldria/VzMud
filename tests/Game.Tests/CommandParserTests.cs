using Game.Core;

namespace Game.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("n", ActionType.MoveCompass)]
    [InlineData("N", ActionType.MoveCompass)]
    [InlineData("south", ActionType.MoveCompass)]
    [InlineData("forward", ActionType.Forward)]
    [InlineData("left", ActionType.TurnLeft)]
    [InlineData("open", ActionType.OpenChest)]
    [InlineData("help", ActionType.Help)]
    [InlineData("auto", ActionType.SetAuto)]
    [InlineData("l", ActionType.Look)]
    [InlineData("examine", ActionType.Look)]
    [InlineData("examine chest", ActionType.Look)]
    [InlineData("i", ActionType.Inventory)]
    [InlineData("sc", ActionType.Score)]
    [InlineData("hp", ActionType.Hp)]
    [InlineData("kill", ActionType.Attack)]
    [InlineData("hit", ActionType.Attack)]
    [InlineData("get", ActionType.Pickup)]
    [InlineData("wield", ActionType.Wield)]
    [InlineData("wear", ActionType.Wear)]
    [InlineData("list", ActionType.ShopList)]
    [InlineData("h", ActionType.History)]
    [InlineData("who", ActionType.Who)]
    [InlineData("color", ActionType.Color)]
    [InlineData("reload", ActionType.Reload)]
    public void Parses_basic_aliases(string text, ActionType expected)
    {
        var cmd = CommandParser.Parse(text);
        Assert.Equal(expected, cmd.Type);
    }

    [Theory]
    [InlineData("北")]
    [InlineData("前進")]
    [InlineData("左轉")]
    [InlineData("撿起")]
    [InlineData("打開")]
    [InlineData("說明")]
    [InlineData("自動")]
    [InlineData("攻擊 哥布林")]
    [InlineData("攻擊哥布林")]
    [InlineData("邀請 小華")]
    [InlineData("移動 3 2")]
    [InlineData("進入地城")]
    public void Chinese_command_verbs_are_unknown(string text)
    {
        var cmd = CommandParser.Parse(text);
        Assert.Equal(ActionType.Unknown, cmd.Type);
    }

    [Fact]
    public void Parses_english_attack_and_invite()
    {
        var attack = CommandParser.Parse("attack goblin");
        Assert.Equal(ActionType.Attack, attack.Type);
        Assert.Equal("goblin", attack.Argument);

        var invite = CommandParser.Parse("invite Ann");
        Assert.Equal(ActionType.PartyInvite, invite.Type);
        Assert.Equal("Ann", invite.Argument);
    }

    [Fact]
    public void Parses_battle_move_coordinates()
    {
        var english = CommandParser.Parse("move 3 2");
        Assert.Equal(ActionType.BattleMove, english.Type);
        Assert.Equal(3, english.TargetX);
        Assert.Equal(2, english.TargetY);
    }

    [Fact]
    public void Parses_reload_code_and_color()
    {
        var reload = CommandParser.Parse("reload code");
        Assert.Equal(ActionType.Reload, reload.Type);
        Assert.Equal("code", reload.Argument);

        var color = CommandParser.Parse("color off");
        Assert.Equal(ActionType.Color, color.Type);
        Assert.Equal("off", color.Argument);

        var examine = CommandParser.Parse("examine chest");
        Assert.Equal(ActionType.Look, examine.Type);
        Assert.Equal("chest", examine.Argument);
    }

    [Fact]
    public void Parses_mud_verbs_case_insensitively()
    {
        Assert.Equal(ActionType.Attack, CommandParser.Parse("KILL g").Type);
        Assert.Equal("g", CommandParser.Parse("KILL g").Argument);
        Assert.Equal(ActionType.Pickup, CommandParser.Parse("Get Potion").Type);
        Assert.Equal(ActionType.Go, CommandParser.Parse("NE").Type);
        Assert.Equal(ActionType.Tell, CommandParser.Parse("TELL Bob hi").Type);
        Assert.Equal(ActionType.PartyInvite, CommandParser.Parse("PARTY INVITE Bob").Type);
        Assert.Equal(ActionType.Say, CommandParser.Parse("'hello").Type);
        Assert.Equal("hello", CommandParser.Parse("'hello").Argument);
        Assert.Equal(ActionType.MoveCompass, CommandParser.Parse("go west").Type);
        Assert.Equal(ActionType.Flee, CommandParser.Parse("FLEE").Type);
        Assert.Equal(ActionType.Flee, CommandParser.Parse("escape").Type);
    }

    [Fact]
    public void Unknown_command_is_rejected_by_type()
    {
        var cmd = CommandParser.Parse("飛天");
        Assert.Equal(ActionType.Unknown, cmd.Type);
    }
}
