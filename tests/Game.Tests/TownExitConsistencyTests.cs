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

    private static void Place(Character ch, TownRoom room)
    {
        ch.Area = AreaKind.Town;
        ch.TownRoom = room;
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

        // Persisted overrides from older versions must not change the displayed exits.
        world.Content.Rooms.Insert(0, new RoomOverride
        {
            MapId = "town", Room = "tavern", Exits = "south (square), nw (hidden)",
            ZhExits = "南（城鎮廣場）、西北（隱藏）", Custom = true
        });

        foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
        {
            Place(ch, room);
            var text = TextExits(world, lang == "zh-TW");
            var compass = world.BuildPlayContext("Visitor").Exits.Select(e => e.Dir).ToList();
            Assert.Equal(compass, text);

            foreach (var dir in new[] { "n", "ne", "e", "se", "s", "sw", "w", "nw" })
            {
                Place(ch, room);
                var result = world.ExecuteText("Visitor", dir);
                Assert.True(result.Ok == text.Contains(dir), room + " " + dir + ": " + string.Join(" ", result.Messages.Select(m => m.Text)));
                if (result.Ok) Assert.NotEqual(room, ch.TownRoom);
                else Assert.Equal(room, ch.TownRoom);
            }
        }
    }

    [Theory]
    [InlineData("en", "south (Town Square), east (Sunlit Temple)")]
    [InlineData("zh-TW", "南（城鎮廣場）、東（晨光神殿）")]
    public void Tavern_lists_and_uses_east_exit_to_temple(string lang, string expected)
    {
        var world = NewWorld(true);
        var ch = Character.CreateNew("Visitor");
        world.Join(ch);
        world.ExecuteText("Visitor", "lang " + lang);
        world.ExecuteText("Visitor", "n");
        Assert.Equal(TownRoom.Tavern, ch.TownRoom);
        Assert.Contains(expected, Look(world));
        Assert.Equal(new[] { "s", "e" }, world.BuildPlayContext("Visitor").Exits.Select(e => e.Dir));
        Assert.True(world.ExecuteText("Visitor", "e").Ok);
        Assert.Equal(TownRoom.Temple, ch.TownRoom);
    }
}
