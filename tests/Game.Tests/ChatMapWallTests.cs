using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class ChatMapWallTests
{
    private static string RepoContentDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
                return candidate;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("Could not locate repo content/ directory.");
    }

    [Fact]
    public void Party_chat_ptell_sends_to_party_members_and_refuses_solo()
    {
        var world = new GameWorld(601);
        world.Join(Character.CreateNew("Alice"));
        world.Join(Character.CreateNew("Bob"));

        var solo = world.ExecuteText("Alice", "ptell hello");
        Assert.False(solo.Ok);

        world.ExecuteText("Alice", "party invite Bob");
        world.ExecuteText("Bob", "party join");

        var sent = world.ExecuteText("Alice", "ptell move east");
        Assert.True(sent.Ok);
        Assert.Contains(sent.Messages, m => m.Scope == MessageScope.Party && m.Text.Contains("move east"));
    }

    [Fact]
    public void Facing_before_bump_and_deterministic_wall_descriptions_and_secret_passages_work()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(602, clock, 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

        var ch = Character.CreateNew("Delver");
        world.Join(ch);
        world.ExecuteText("Delver", "enter");
        // At (1,1), North (1,0) is a wall; default facing is East or South
        ch.Facing = Direction.East;

        // First move North turns without bumping
        var turn = world.ExecuteText("Delver", "n");
        Assert.True(turn.Ok);
        Assert.Equal(Direction.North, ch.Facing);
        Assert.Contains("turn to face north", string.Join(" ", turn.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);

        // Second move North while already facing North bumps
        var bump = world.ExecuteText("Delver", "n");
        Assert.False(bump.Ok);
        Assert.Contains("bump into the wall", string.Join(" ", bump.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);

        // Deterministic look wall
        var w1 = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Delver", "look wall").Messages.Select(m => m.Text)));
        var w2 = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Delver", "look n").Messages.Select(m => m.Text)));
        Assert.Equal(w1, w2);
        Assert.Contains("[north wall]", w1);

        // Look through open east exit describes beyond
        var openEast = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Delver", "look e").Messages.Select(m => m.Text)));
        Assert.Contains("(2,1)", openEast);

        // Secret passage at (1,1) south: push stone discovers it, saved per player, then 's' traverses to (1,3)
        var disc = world.ExecuteText("Delver", "push stone");
        Assert.True(disc.Ok);
        Assert.Contains("dungeon1-start-secret", ch.DiscoveredSecrets);

        var pass = world.ExecuteText("Delver", "s");
        Assert.True(pass.Ok);
        Assert.Equal(1, ch.X);
        Assert.Equal(3, ch.Y);
    }

    [Fact]
    public void Minimap_snapshot_includes_walls_occupants_and_respects_fog()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(603, clock, 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

        var rogue = Character.CreateNew("Scout");
        rogue.ClassId = "nightblade";
        rogue.SkillLevels["beast-sense"] = 2;
        rogue.Mana = 30;
        rogue.MaxMana = 30;
        world.Join(rogue);
        world.ExecuteText("Scout", "enter");

        world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 10, MaxHp = 10 });
        var snap1 = world.BuildSnapshot("Scout");
        var t21 = snap1.Tiles.First(t => t.X == 2 && t.Y == 1);
        Assert.True(t21.WallN);
        Assert.True(t21.MonsterCount >= 1);

        // Cast Fog on (2,1) -> hides monster count on minimap
        var fog = world.ExecuteText("Scout", "cast fog e");
        Assert.True(fog.Ok);
        var snap2 = world.BuildSnapshot("Scout");
        var t21Fog = snap2.Tiles.First(t => t.X == 2 && t.Y == 1);
        Assert.Equal(0, t21Fog.MonsterCount);
        Assert.Equal("~", t21Fog.EffectGlyph);
    }

    [Fact]
    public async Task Web_chat_streams_structured_messages_and_replays_history_on_reconnect()
    {
        int port;
        using (var p = new TcpListener(IPAddress.Loopback, 0)) { p.Start(); port = ((IPEndPoint)p.LocalEndpoint).Port; }
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-chat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);

        await using var host = new GameServerHost(0, 0, dir, seed: 604, launch: new ServerLaunchOptions
        {
            WebPort = port, WebBind = "127.0.0.1"
        });
        await host.StartAsync();

        // Check HTML has Chat tab, unread badge, and '打字 / Type'
        using var http = new HttpClient();
        var html = await http.GetStringAsync($"http://127.0.0.1:{host.WebPort}/");
        Assert.Contains("chatBadge", html);
        Assert.Contains("打字 / Type", html);

        // Connect WebSocket, login, send global chat, receive structured chat message
        using var ws1 = new ClientWebSocket();
        await ws1.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
        var buf = new byte[16384];
        async Task<string> Recv(ClientWebSocket s)
        {
            using var ms = new MemoryStream();
            while (true)
            {
                var r = await s.ReceiveAsync(buf, CancellationToken.None);
                ms.Write(buf, 0, r.Count);
                if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
        async Task Send(ClientWebSocket s, object o) =>
            await s.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o)), WebSocketMessageType.Text, true, CancellationToken.None);

        _ = await Recv(ws1); // hello
        await Send(ws1, new { op = "login", name = "Chatter", password = "chatpassword1" });
        await Task.Delay(150);
        await Send(ws1, new { op = "cmd", text = "chat hello world" });

        var sawChat = false;
        for (var i = 0; i < 12; i++)
        {
            var m = await Recv(ws1);
            if (m.Contains("\"type\":\"chat\"") && m.Contains("hello world")) { sawChat = true; break; }
        }
        Assert.True(sawChat);

        await Send(ws1, new { op = "cmd", text = "quit" });
        await Task.Delay(150);

        // Reconnect and verify chatHistory contains "hello world"
        using var ws2 = new ClientWebSocket();
        await ws2.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
        _ = await Recv(ws2); // hello
        await Send(ws2, new { op = "login", name = "Chatter", password = "chatpassword1" });
        var sawHistory = false;
        for (var i = 0; i < 12; i++)
        {
            var m = await Recv(ws2);
            if (m.Contains("\"type\":\"chatHistory\"") && m.Contains("hello world")) { sawHistory = true; break; }
        }
        Assert.True(sawHistory);
    }
}
