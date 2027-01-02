using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class TownExitConsistencyTests
{
    private static GameWorld NewWorld(bool content)
    {
        var world = new GameWorld(924, new ManualGameClock(), 1000);
        if (!content) return world;
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (File.Exists(Path.Combine(candidate, "world.json")))
            {
                Assert.Null(world.ApplyContent(new ContentFolderStore(candidate).Load()));
                return world;
            }
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("content");
    }

    private static string Look(GameWorld world) =>
        ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Visitor", "look").Messages.Select(m => m.Text)));

    private static List<string> TextExits(GameWorld world, bool zh)
    {
        var prefix = zh ? "出口：" : "Exits:";
        var line = Look(world).Split('\n').Select(l => l.Trim()).Single(l => l.StartsWith(prefix));
        var dirs = new Dictionary<string, string>
        {
            ["north"]="n", ["east"]="e", ["south"]="s", ["west"]="w", ["down"]="d",
            ["北"]="n", ["東"]="e", ["南"]="s", ["西"]="w", ["下"]="d"
        };
        return Regex.Split(line.Substring(prefix.Length), @"[,，、]").Select(part =>
        {
            var m = Regex.Match(part.Trim(), @"^([^\s(（]+)");
            Assert.True(m.Success, part);
            Assert.True(dirs.ContainsKey(m.Groups[1].Value), "Unexpected exit: " + part);
            return dirs[m.Groups[1].Value];
        }).ToList();
    }

    private static void Place(GameWorld world, Character ch, TownRoom room)
    {
        ch.Area = AreaKind.Town;
        ch.TownRoom = room;
        ch.TownGridVersion = 0;
        world.ExecuteText("Visitor", "look");
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("en", true)]
    [InlineData("zh-TW", false)]
    [InlineData("zh-TW", true)]
    public void Look_compass_and_actual_town_movement_have_the_same_exits(string lang, bool content)
    {
        var world = NewWorld(content);
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);
        world.ExecuteText("Visitor", "lang " + lang);

        // Persisted overrides from older versions must not change the grid-derived exits.
        world.Content.Rooms.Insert(0, new RoomOverride
        {
            MapId = "town", Room = "tavern", Exits = "south (square), nw (hidden)",
            ZhExits = "南（城鎮廣場）、西北（隱藏）", Custom = true
        });

        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            Place(world, ch, room);
            var text = TextExits(world, lang == "zh-TW");
            var compass = world.BuildPlayContext("Visitor").Exits.Select(e => e.Dir).ToList();
            Assert.Equal(compass, text);

            foreach (var dir in new[] { "n", "e", "s", "w" })
            {
                Place(world, ch, room);
                var startPos = (ch.TownMapId, ch.X, ch.Y);
                var result = world.ExecuteText("Visitor", dir);
                Assert.True(result.Ok == text.Contains(dir), room + " " + dir + ": " + string.Join(" ", result.Messages.Select(m => m.Text)));
                if (result.Ok) Assert.NotEqual(startPos, (ch.TownMapId, ch.X, ch.Y));
                else Assert.Equal(startPos, (ch.TownMapId, ch.X, ch.Y));
            }
        }
    }

    [Theory]
    [InlineData("en", "south (Town Street)")]
    [InlineData("zh-TW", "南（城鎮街道）")]
    public void Tavern_entrance_lists_door_back_to_town_street(string lang, string expected)
    {
        var world = NewWorld(true);
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);
        world.ExecuteText("Visitor", "lang " + lang);
        Place(world, ch, TownRoom.Tavern);
        Assert.Equal("town:tavern", ch.TownMapId);
        Assert.Contains(expected, Look(world));
        Assert.True(world.ExecuteText("Visitor", "s").Ok);
        Assert.Equal(MapIds.Town, ch.TownMapId);
    }
}
