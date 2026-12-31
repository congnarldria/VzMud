using Game.Core;

namespace Game.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("北", ActionType.MoveCompass)]
    [InlineData("n", ActionType.MoveCompass)]
    [InlineData("N", ActionType.MoveCompass)]
    [InlineData("south", ActionType.MoveCompass)]
    [InlineData("前進", ActionType.Forward)]
    [InlineData("左轉", ActionType.TurnLeft)]
    [InlineData("撿起", ActionType.Pickup)]
    [InlineData("打開", ActionType.OpenChest)]
    [InlineData("說明", ActionType.Help)]
    [InlineData("自動", ActionType.SetAuto)]
    [InlineData("l", ActionType.Look)]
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
    public void Parses_basic_aliases(string text, ActionType expected)
    {
        var cmd = CommandParser.Parse(text);
        Assert.Equal(expected, cmd.Type);
    }

    [Fact]
    public void Parses_chinese_attack_with_and_without_space()
    {
        var spaced = CommandParser.Parse("攻擊 哥布林");
        Assert.Equal(ActionType.Attack, spaced.Type);
        Assert.Equal("哥布林", spaced.Argument);

        var glued = CommandParser.Parse("攻擊哥布林");
        Assert.Equal(ActionType.Attack, glued.Type);
        Assert.Equal("哥布林", glued.Argument);
    }

    [Fact]
    public void Parses_english_attack_and_invite()
    {
        var attack = CommandParser.Parse("attack goblin");
        Assert.Equal(ActionType.Attack, attack.Type);
        Assert.Equal("goblin", attack.Argument);

        var invite = CommandParser.Parse("邀請 小華");
        Assert.Equal(ActionType.PartyInvite, invite.Type);
        Assert.Equal("小華", invite.Argument);
    }

    [Fact]
    public void Parses_battle_move_coordinates()
    {
        var cmd = CommandParser.Parse("移動 3 2");
        Assert.Equal(ActionType.BattleMove, cmd.Type);
        Assert.Equal(3, cmd.TargetX);
        Assert.Equal(2, cmd.TargetY);

        var english = CommandParser.Parse("move 3 2");
        Assert.Equal(ActionType.BattleMove, english.Type);
        Assert.Equal(3, english.TargetX);
        Assert.Equal(2, english.TargetY);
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
