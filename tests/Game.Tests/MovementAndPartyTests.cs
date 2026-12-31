using Game.Core;

namespace Game.Tests;

public class MovementAndPartyTests
{
    [Fact]
    public void Compass_and_facing_movement_are_server_resolved()
    {
        var world = new GameWorld(1);
        world.Join(Character.CreateNew("甲"));
        world.ExecuteText("甲", "enter");
        var p = world.GetPlayer("甲")!;
        Assert.Equal(AreaKind.Dungeon, p.Character.Area);
        Assert.Equal(1, p.Character.X);
        Assert.Equal(1, p.Character.Y);
        Assert.Equal(Direction.East, p.Character.Facing);

        world.ExecuteText("甲", "forward");
        Assert.Equal(2, p.Character.X);
        Assert.Equal(1, p.Character.Y);

        world.ExecuteText("甲", "left");
        Assert.Equal(Direction.North, p.Character.Facing);
        var blocked = world.ExecuteText("甲", "forward");
        Assert.Contains(blocked.Messages, m => m.Text.Contains("wall") || m.Text.Contains("Wall"));
        Assert.Equal(2, p.Character.X);
        Assert.Equal(1, p.Character.Y);

        world.ExecuteText("甲", "west");
        Assert.Equal(1, p.Character.X);
        Assert.Equal(Direction.West, p.Character.Facing);
    }

    [Fact]
    public void Party_moves_together_on_the_same_tile()
    {
        var world = new GameWorld(2);
        world.Join(Character.CreateNew("甲"));
        world.Join(Character.CreateNew("乙"));
        world.ExecuteText("甲", "invite 乙");
        world.ExecuteText("乙", "accept");
        world.ExecuteText("甲", "enter");
        world.ExecuteText("甲", "e");

        Assert.Equal(2, world.GetPlayer("甲")!.Character.X);
        Assert.Equal(2, world.GetPlayer("乙")!.Character.X);
        Assert.Equal(1, world.GetPlayer("乙")!.Character.Y);
    }

    [Fact]
    public void Tile_holds_at_most_four_characters()
    {
        var world = new GameWorld(3);
        foreach (var name in new[] { "P1", "P2", "P3", "P4", "P5", "P6", "P7", "P8", "P9", "P10" })
        {
            world.Join(Character.CreateNew(name));
            var entered = world.ExecuteText(name, "enter");
            Assert.True(entered.Ok);
        }

        world.Join(Character.CreateNew("戊"));
        var blocked = world.ExecuteText("戊", "enter");
        Assert.False(blocked.Ok);
        Assert.Contains(blocked.Messages, m => m.Text.Contains("crowded") || m.Text.Contains("at most"));
        Assert.Equal(AreaKind.Town, world.GetPlayer("戊")!.Character.Area);
    }

    [Fact]
    public void Party_cannot_enter_tile_that_would_exceed_four()
    {
        var world = new GameWorld(4);
        foreach (var name in new[] { "甲", "乙", "丙", "丁" })
        {
            world.Join(Character.CreateNew(name));
            world.ExecuteText(name, "enter");
        }

        world.ExecuteText("甲", "invite 乙");
        world.ExecuteText("乙", "accept");
        world.ExecuteText("丙", "invite 丁");
        world.ExecuteText("丁", "accept");

        world.ExecuteText("甲", "e");
        world.ExecuteText("丙", "e");
        Assert.Equal(2, world.GetPlayer("丙")!.Character.X);
        Assert.Equal(2, world.GetPlayer("丁")!.Character.X);

        world.Join(Character.CreateNew("戊"));
        world.ExecuteText("戊", "enter");
        // Owner rule: maxPlayersPerTile is now 10 (5th player settles normally, and tile is Crowded > 4 bodies)
        var fifth = world.ExecuteText("戊", "e");
        Assert.True(fifth.Ok);
        Assert.False(world.GetPlayer("戊")!.PassingThrough);
        Assert.True(world.GetCrowdingMalus(2, 1, out var cEn, out _) > 0);
        Assert.Equal("(Crowded)", cEn);
    }

    [Fact]
    public void Client_cannot_pick_arbitrary_coordinates_outside_engine()
    {
        var world = new GameWorld(5);
        world.Join(Character.CreateNew("甲"));
        world.ExecuteText("甲", "enter");
        var beforeX = world.GetPlayer("甲")!.Character.X;
        world.ExecuteText("甲", "move 9 9");
        Assert.Equal(beforeX, world.GetPlayer("甲")!.Character.X);
    }

    [Fact]
    public void Prefix_and_index_work_for_inventory_targets()
    {
        var world = new GameWorld(6);
        world.Join(Character.CreateNew("Ann"));
        var first = world.ExecuteText("Ann", "drop p");
        Assert.Contains(first.Messages, m => m.Text.Contains("drop"));
        Assert.Equal(1, world.GetPlayer("Ann")!.Character.Inventory.Count(i => i.Kind == ItemKind.Potion));

        world.ExecuteText("Ann", "get all");
        var bad = world.ExecuteText("Ann", "drop potion 9");
        Assert.False(bad.Ok);
        Assert.Contains(bad.Messages, m => m.Text.Contains("potion 9") || m.Text.Contains("no potion 9") || m.Text.Contains("There is no"));
    }
}
