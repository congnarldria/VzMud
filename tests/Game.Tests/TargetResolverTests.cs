using Game.Core;

namespace Game.Tests;

public class TargetResolverTests
{
    private sealed class Named
    {
        public Named(string id) { Id = id; }
        public string Id { get; }
    }

    private static readonly Named[] Room =
    {
        new Named("goblin"),
        new Named("guard"),
        new Named("goblin")
    };

    private static IEnumerable<string> Ids(Named n) => new[] { n.Id };

    [Theory]
    [InlineData("g")]
    [InlineData("go")]
    [InlineData("gob")]
    [InlineData("goblin")]
    [InlineData("G")]
    [InlineData("GOB")]
    [InlineData("Goblin")]
    public void Any_prefix_of_the_id_matches(string prefix)
    {
        var match = TargetResolver.Resolve(Room, Ids, prefix, "en");
        Assert.True(match.Success);
        Assert.Equal("goblin", match.Value!.Id);
        Assert.Same(Room[0], match.Value);
    }

    [Fact]
    public void Ties_resolve_to_the_first_match_in_list_order()
    {
        var match = TargetResolver.Resolve(Room, Ids, "g", "en");
        Assert.True(match.Success);
        Assert.Same(Room[0], match.Value);
        Assert.Equal(3, match.MatchCount);
    }

    [Theory]
    [InlineData("g 1", 0)]
    [InlineData("g 2", 1)]
    [InlineData("goblin 2", 2)]
    [InlineData("GOBLIN 1", 0)]
    public void Optional_index_selects_the_nth_match(string argument, int expectedIndex)
    {
        var match = TargetResolver.Resolve(Room, Ids, argument, "en");
        Assert.True(match.Success);
        Assert.Same(Room[expectedIndex], match.Value);
    }

    [Fact]
    public void Out_of_range_index_returns_a_clear_error()
    {
        var match = TargetResolver.Resolve(Room, Ids, "g 4", "en");
        Assert.False(match.Success);
        Assert.Null(match.Value);
        Assert.Contains("g 4", match.Error);
        Assert.Contains("3", match.Error);
    }

    [Fact]
    public void Player_names_use_the_same_prefix_rules()
    {
        var world = new GameWorld(21);
        world.Join(Character.CreateNew("Alice"));
        world.Join(Character.CreateNew("Amy"));
        world.Join(Character.CreateNew("Bob"));

        var tell = world.ExecuteText("bob", "TELL a hello");
        Assert.True(tell.Ok);
        Assert.Contains(tell.Messages, m => m.ActorName == "Bob" && m.Text.Contains("Alice"));
        Assert.Contains(tell.Messages, m => m.ActorName == "Alice" && m.Text.Contains("hello"));
        Assert.DoesNotContain(tell.Messages, m => m.ActorName == "Amy");

        var second = world.ExecuteText("Bob", "tell a 2 yo");
        Assert.Contains(second.Messages, m => m.ActorName == "Amy" && m.Text.Contains("yo"));
    }

    [Fact]
    public void Commands_aliases_ids_and_login_names_are_case_insensitive()
    {
        var world = new GameWorld(22);
        world.Join(Character.CreateNew("Hero"));
        world.Join(Character.CreateNew("Sidekick"));

        var look = world.ExecuteText("HERO", "L");
        Assert.Contains(look.Messages, m => m.Text.Contains("Town Square"));

        world.ExecuteText("hero", "ALIAS ATK kill $*");
        var aliases = world.ExecuteText("Hero", "alias");
        Assert.Contains(aliases.Messages, m => m.Text.Contains("ATK") || m.Text.Contains("atk"));

        var invite = world.ExecuteText("HERO", "PARTY INVITE side");
        Assert.Contains(invite.Messages, m => m.Text.Contains("Sidekick"));
        var join = world.ExecuteText("SIDEKICK", "party join");
        Assert.True(join.Ok);

        world.ExecuteText("hero", "enter");
        world.ExecuteText("hero", "E");
        var room = world.ExecuteText("hero", "E");
        Assert.DoesNotContain(room.Messages, m => m.Text.Contains("fight begins") || m.Text.Contains("Combat begins"));
        Assert.Null(world.GetPlayer("Hero")!.BattleId);

        var hit = world.ExecuteText("hero", "KILL G");
        Assert.DoesNotContain(hit.Messages, m => m.Text.Contains("No match"));
        Assert.Contains(hit.Messages, m => m.Text.Contains("engages") || m.Text.Contains("[Combat]"));
    }

    [Fact]
    public void Chinese_monster_names_are_not_target_ids()
    {
        var goblin = MonsterCatalog.Goblin(1);
        Assert.False(TargetResolver.MatchesAny(TargetResolver.MonsterIds(goblin), "哥布林"));
        Assert.True(TargetResolver.MatchesAny(TargetResolver.MonsterIds(goblin), "gob"));
    }
}
