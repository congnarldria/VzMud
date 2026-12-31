using Game.Core;

namespace Game.Tests;

public class CommandParserTests
{
    [Theory]
    [InlineData("北", ActionType.MoveCompass)]
    [InlineData("n", ActionType.MoveCompass)]
    [InlineData("south", ActionType.MoveCompass)]
    [InlineData("前進", ActionType.Forward)]
    [InlineData("左轉", ActionType.TurnLeft)]
    [InlineData("撿起", ActionType.Pickup)]
    [InlineData("打開", ActionType.OpenChest)]
    [InlineData("說明", ActionType.Help)]
    [InlineData("自動", ActionType.SetAuto)]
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
    }

    [Fact]
    public void Unknown_command_is_rejected_by_type()
    {
        var cmd = CommandParser.Parse("飛天");
        Assert.Equal(ActionType.Unknown, cmd.Type);
    }
}
