using Game.Core;

namespace Game.Tests;

public class AliasTests
{
    [Fact]
    public void Alias_delete_is_case_insensitive_and_reports_missing_names()
    {
        var world = new GameWorld(31);
        world.Join(Character.CreateNew("Ann"));

        var set = world.ExecuteText("Ann", "alias Map look");
        Assert.Contains(set.Messages, m => m.Text.Contains("Alias Map = look"));

        var missing = world.ExecuteText("Ann", "alias -d nope");
        Assert.False(missing.Ok);
        Assert.Contains(missing.Messages, m => m.Text.Contains("No alias named nope"));

        var deleted = world.ExecuteText("Ann", "ALIAS -D map");
        Assert.True(deleted.Ok);
        Assert.Contains(deleted.Messages, m => m.Text.Contains("Deleted alias map"));
        Assert.False(world.GetPlayer("Ann")!.Character.Aliases.ContainsKey("Map"));

        var list = world.ExecuteText("Ann", "alias");
        Assert.Contains(list.Messages, m => m.Text.Contains("You have no aliases"));
    }

    [Fact]
    public void Alias_delete_is_saved_on_the_character()
    {
        var world = new GameWorld(32);
        var character = Character.CreateNew("Bea");
        world.Join(character);
        world.ExecuteText("Bea", "alias m map");
        world.ExecuteText("Bea", "alias -d m");

        Assert.Empty(character.Aliases);

        world.Leave("Bea");
        world.Join(character);
        var list = world.ExecuteText("Bea", "alias");
        Assert.Contains(list.Messages, m => m.Text.Contains("You have no aliases"));
    }

    [Fact]
    public void Self_alias_and_cycles_are_rejected_at_set_time()
    {
        var world = new GameWorld(33);
        world.Join(Character.CreateNew("Cara"));

        var self = world.ExecuteText("Cara", "alias map map");
        Assert.False(self.Ok);
        Assert.Contains(self.Messages, m => m.Text.Contains("cannot expand to itself"));
        Assert.False(world.GetPlayer("Cara")!.Character.Aliases.ContainsKey("map"));

        var first = world.ExecuteText("Cara", "alias map m");
        Assert.True(first.Ok);
        var cycle = world.ExecuteText("Cara", "alias m map");
        Assert.False(cycle.Ok);
        Assert.Contains(cycle.Messages, m => m.Text.Contains("would loop"));
        Assert.False(world.GetPlayer("Cara")!.Character.Aliases.ContainsKey("m"));
        Assert.Equal("m", world.GetPlayer("Cara")!.Character.Aliases["map"]);
    }

    [Fact]
    public void Saved_self_alias_stops_and_runs_the_built_in_map()
    {
        var world = new GameWorld(34);
        var character = Character.CreateNew("Drew");
        character.Aliases["map"] = "map";
        character.Aliases["m"] = "map";
        world.Join(character);

        var town = world.ExecuteText("Drew", "m");
        Assert.Contains(town.Messages, m => m.Text.Contains("map only works in the dungeon"));

        world.ExecuteText("Drew", "enter");
        var dungeon = world.ExecuteText("Drew", "m");
        Assert.Contains(dungeon.Messages, m => m.Text.Contains("[Minimap]"));
        var direct = world.ExecuteText("Drew", "map");
        Assert.Contains(direct.Messages, m => m.Text.Contains("[Minimap]"));
    }

    [Fact]
    public void Saved_cycle_from_the_owner_sequence_still_shows_the_map()
    {
        var world = new GameWorld(35);
        var character = Character.CreateNew("Erin");
        character.Aliases["map"] = "m";
        character.Aliases["m"] = "map";
        world.Join(character);
        world.ExecuteText("Erin", "enter");

        var shown = world.ExecuteText("Erin", "m");
        Assert.Contains(shown.Messages, m => m.Text.Contains("[Minimap]"));
        Assert.DoesNotContain(shown.Messages, m => m.Text.Contains("I don't understand"));
    }

    [Fact]
    public void Map_works_in_the_dungeon_and_explains_itself_in_town()
    {
        var world = new GameWorld(36);
        world.Join(Character.CreateNew("Fay"));

        var town = world.ExecuteText("Fay", "map");
        Assert.Contains(town.Messages, m => m.Text.Contains("map only works in the dungeon"));
        Assert.Contains(town.Messages, m => m.Text.Contains("Town has no dungeon minimap"));

        world.ExecuteText("Fay", "enter");
        var dungeon = world.ExecuteText("Fay", "map");
        Assert.Contains(dungeon.Messages, m => m.Text.Contains("[Minimap]"));
    }

    [Fact]
    public void Loaded_aliases_stay_case_insensitive()
    {
        var world = new GameWorld(37);
        var character = Character.CreateNew("Gus");
        character.Aliases = new Dictionary<string, string> { ["MAP"] = "look" };
        world.Join(character);

        var look = world.ExecuteText("Gus", "map");
        Assert.Contains(look.Messages, m => m.Text.Contains("Town Square"));
    }
}
