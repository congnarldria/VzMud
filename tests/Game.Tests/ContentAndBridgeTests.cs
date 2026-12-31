using System.Net;
using System.Text;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class ContentAndBridgeTests
{
    [Fact]
    public void Valid_content_reload_changes_a_monster_name_live()
    {
        var dir = NewDir("content-ok");
        var store = new ContentFolderStore(dir);
        store.SeedIfMissing(ContentPack.CreateBuiltIn());
        var world = new GameWorld(51);
        world.ContentStore = store;
        Assert.Null(world.ApplyContent(store.Load()));
        world.Join(Character.CreateNew("Hero"));
        world.ExecuteText("Hero", "enter");
        world.ExecuteText("Hero", "e");
        world.ExecuteText("Hero", "e");
        var before = world.ExecuteText("Hero", "look");
        Assert.Contains(before.Messages, m => m.Text.Contains("Goblin"));

        var monsters = Path.Combine(dir, "monsters.json");
        File.WriteAllText(monsters, File.ReadAllText(monsters).Replace("\"Goblin\"", "\"Cave Goblin\""));
        using var watcher = new ContentWatcher(store, world, _ => { });
        Assert.True(watcher.ReloadNow("test"));

        var after = world.ExecuteText("Hero", "look");
        Assert.Contains(after.Messages, m => m.Text.Contains("Cave Goblin"));
    }

    [Fact]
    public void Invalid_content_keeps_the_last_good_version()
    {
        var dir = NewDir("content-bad");
        var store = new ContentFolderStore(dir);
        store.SeedIfMissing(ContentPack.CreateBuiltIn());
        var world = new GameWorld(52);
        world.ContentStore = store;
        Assert.Null(world.ApplyContent(store.Load()));
        world.Join(Character.CreateNew("Hero"));
        world.ExecuteText("Hero", "enter");
        world.ExecuteText("Hero", "e");
        world.ExecuteText("Hero", "e");

        File.WriteAllText(Path.Combine(dir, "monsters.json"), "{ this is not json");
        using var watcher = new ContentWatcher(store, world, _ => { });
        Assert.False(watcher.ReloadNow("test"));
        Assert.False(string.IsNullOrWhiteSpace(watcher.LastError));

        var look = world.ExecuteText("Hero", "look");
        Assert.Contains(look.Messages, m => m.Text.Contains("Goblin"));
    }

    [Fact]
    public void Builder_commands_write_placements_and_rooms()
    {
        var dir = NewDir("content-build");
        var store = new ContentFolderStore(dir);
        store.SeedIfMissing(ContentPack.CreateBuiltIn());
        var world = new GameWorld(53);
        world.ContentStore = store;
        Assert.Null(world.ApplyContent(store.Load()));
        world.Admins.Add("Owner");
        world.Join(Character.CreateNew("Owner"));
        world.Join(Character.CreateNew("Guest"));

        var denied = world.ExecuteText("Guest", "here");
        Assert.Contains(denied.Messages, m => m.Text.Contains("Only admins"));

        var here = world.ExecuteText("Owner", "here");
        Assert.Contains(here.Messages, m => m.Text.Contains("town") && m.Text.Contains("1,3"));

        var added = world.ExecuteText("Owner", "npc add person Guard");
        Assert.Contains(added.Messages, m => m.Text.Contains("Placed"));
        var placements = File.ReadAllText(Path.Combine(dir, "placements.json"));
        Assert.Contains("person", placements);
        Assert.Contains("Guard", placements);

        var look = world.ExecuteText("Owner", "look");
        Assert.Contains(look.Messages, m => m.Text.Contains("Guard"));

        var listed = world.ExecuteText("Owner", "npc list");
        Assert.Contains(listed.Messages, m => m.Text.Contains("Guard"));

        var desc = world.ExecuteText("Owner", "desc here The square smells of rain.");
        Assert.Contains(desc.Messages, m => m.Text.Contains("Description updated"));
        Assert.Contains("smells of rain", File.ReadAllText(Path.Combine(dir, "rooms.json")));
        var lookAgain = world.ExecuteText("Owner", "look");
        Assert.Contains(lookAgain.Messages, m => m.Text.Contains("smells of rain"));

        var id = world.Content.Placements.Last(p => p.Name == "Guard").Id;
        var removed = world.ExecuteText("Owner", "npc remove " + id);
        Assert.Contains(removed.Messages, m => m.Text.Contains("Removed"));
        Assert.DoesNotContain(id, File.ReadAllText(Path.Combine(dir, "placements.json")));
    }

    [Fact]
    public void Hmac_signature_matches_the_known_vector()
    {
        var body = Encoding.UTF8.GetBytes("{\"id\":\"ask-1\",\"text\":\"hello\"}");
        var header = BridgeSigner.Sign("test-secret", 1700000000, body);
        Assert.Equal("t=1700000000,v1=4690010d1379c597980643a1dcd24435cfa1ed6a71bafe97a9e7a6f67f400082", header);
    }

    [Fact]
    public void Inbox_delivers_online_queues_offline_and_tolerates_partial_lines()
    {
        var dir = NewDir("bridge");
        using var bridge = new BridgeService(dir, null, _ => { });
        var inbox = Path.Combine(dir, "inbox.jsonl");

        File.WriteAllText(inbox, "{\"replyTo\":\"1\",\"player\":\"Ann\",\"text\":\"Hello Ann\",\"from\":\"VzGame\"}\n{\"replyTo\":\"2\",\"player\":\"Bob\",\"text\":\"Hel");
        var online = bridge.TakeDeliverable(name => name == "Ann");
        Assert.Single(online);
        Assert.Equal("Hello Ann", online[0].Text);
        Assert.Empty(bridge.TakeDeliverable(name => name == "Bob"));

        File.AppendAllText(inbox, "lo Bob\",\"from\":\"VzGame\"}\n");
        Assert.Empty(bridge.TakeDeliverable(name => name == "Ann"));
        var queued = bridge.TakeForPlayer("Bob");
        Assert.Single(queued);
        Assert.Equal("Hello Bob", queued[0].Text);
    }

    [Fact]
    public void Ask_is_limited_to_bot_players_and_writes_the_outbox()
    {
        var dir = NewDir("bridge-ask");
        using var bridge = new BridgeService(dir, "http://127.0.0.1:9/unused", _ => { });
        var world = new GameWorld(54);
        world.Bridge = bridge;
        world.BotPlayers.Add("Ann");
        world.Join(Character.CreateNew("Ann"));
        world.Join(Character.CreateNew("Bob"));

        var denied = world.ExecuteText("Bob", "ask hello");
        Assert.Contains(denied.Messages, m => m.Text.Contains("bot players"));

        var missing = world.ExecuteText("Ann", "ask hello");
        Assert.Contains(missing.Messages, m => m.Text.Contains("bridge isn't configured"));
        var outbox = File.ReadAllText(Path.Combine(dir, "outbox.jsonl"));
        Assert.Contains("\"player\":\"Ann\"", outbox);
        Assert.Contains("hello", outbox);

        var again = world.ExecuteText("Ann", "ask again");
        Assert.Contains(again.Messages, m => m.Text.Contains("Wait a few seconds"));
    }

    private static string NewDir(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-" + prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
