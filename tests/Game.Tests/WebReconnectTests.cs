using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public partial class WebReconnectTests
{
    private sealed class Client : IDisposable
    {
        private readonly ClientWebSocket _ws = new ClientWebSocket();
        private readonly List<JsonElement> _messages = new List<JsonElement>();
        private int _cursor;
        public volatile bool Closed;
        public string Token = "";
        public string Session = "";
        public long LastSeq;

        public static async Task<Client> Open(GameServerHost host)
        {
            var c = new Client();
            await c._ws.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
            _ = Task.Run(c.ReadLoop);
            await c.Wait(m => Type(m) == "hello");
            return c;
        }

        private async Task ReadLoop()
        {
            var buf = new byte[16384];
            try
            {
                while (true)
                {
                    using var ms = new MemoryStream();
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await _ws.ReceiveAsync(buf, CancellationToken.None);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        ms.Write(buf, 0, r.Count);
                    } while (!r.EndOfMessage);
                    using var doc = JsonDocument.Parse(ms.ToArray());
                    lock (_messages) _messages.Add(doc.RootElement.Clone());
                }
            }
            catch (Exception) { }
            finally { Closed = true; }
        }

        public async Task Send(object payload)
        {
            await _ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload)), WebSocketMessageType.Text, true, CancellationToken.None);
        }

        public async Task<JsonElement> Wait(Func<JsonElement, bool> predicate)
        {
            var until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until)
            {
                lock (_messages)
                {
                    while (_cursor < _messages.Count)
                    {
                        var m = _messages[_cursor++];
                        if (Type(m) == "text" && m.TryGetProperty("seq", out var seq)) LastSeq = seq.GetInt64();
                        if (predicate(m)) return m;
                    }
                }
                await Task.Delay(20);
            }
            throw new TimeoutException("Expected websocket message. Received: " + string.Join("\n", All().Select(m => m.GetRawText())));
        }

        public List<JsonElement> All()
        {
            lock (_messages) return _messages.ToList();
        }

        public async Task<JsonElement> Login(string name, bool remember = true)
        {
            await Send(new { op = "login", name, password = "reconnectpass1", remember, replay = true });
            var auth = await Wait(m => Type(m) == "auth");
            Assert.True(auth.GetProperty("ok").GetBoolean());
            Token = auth.GetProperty("token").GetString() ?? "";
            if (Token.Length == 0 && auth.TryGetProperty("reconnectToken", out var temp)) Token = temp.GetString() ?? "";
            Session = auth.GetProperty("session").GetString() ?? "";
            await Sync();
            return auth;
        }

        public async Task<JsonElement> Resume(Client previous)
        {
            await Send(new { op = "resume", token = previous.Token, replay = true, session = previous.Session, lastSeq = previous.LastSeq });
            var auth = await Wait(m => Type(m) == "auth");
            if (auth.GetProperty("ok").GetBoolean())
                Session = auth.GetProperty("session").GetString() ?? "";
            return auth;
        }

        public async Task Sync()
        {
            await Send(new { op = "ping" });
            await Wait(m => Type(m) == "pong");
        }

        public void Abort() => _ws.Abort();

        public void Dispose()
        {
            _ws.Abort();
            _ws.Dispose();
        }
    }

    private static string Type(JsonElement m) => m.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
    private static bool HasText(JsonElement m, string text) => Type(m) == "text" && m.GetProperty("text").GetString()!.Contains(text);

    private static async Task<GameServerHost> Start(int grace = 600)
    {
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-reconnect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var host = new GameServerHost(0, 0, dir, seed: 501, launch: new ServerLaunchOptions
        {
            WebPort = port,
            WebBind = "127.0.0.1",
            WebLinkDeadSeconds = grace
        });
        await host.StartAsync();
        return host;
    }

    private static async Task Until(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(8);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Condition was not met.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Resume_takes_over_half_open_connection_preserves_state_and_replays_unread_output()
    {
        await using var host = await Start();
        using var first = await Client.Open(host);
        await first.Login("MobileHero");
        using var other = await Client.Open(host);
        await other.Login("Observer");

        var player = host.World.GetPlayer("MobileHero")!;
        lock (host.State.Sync)
        {
            player.FollowTarget = "Observer";
            player.LastTarget = "preserved-target";
            player.Character.Gold = 321;
        }
        var position = (player.Character.Area, player.Character.X, player.Character.Y, player.Character.TownRoom);

        // The old connection receives output that the suspended browser never processed.
        await other.Send(new { op = "cmd", text = "tell MobileHero unread-before-takeover" });
        await Until(() => first.All().Any(m => HasText(m, "unread-before-takeover")));

        using var second = await Client.Open(host);
        var auth = await second.Resume(first);
        Assert.True(auth.GetProperty("ok").GetBoolean());
        Assert.True(auth.GetProperty("restored").GetBoolean());
        Assert.Equal(first.Session, second.Session);
        await second.Wait(m => HasText(m, "unread-before-takeover"));
        await first.Wait(m => Type(m) == "replaced");
        await Until(() => first.Closed);

        var current = host.World.GetPlayer("MobileHero")!;
        Assert.Same(player, current);
        Assert.True(current.Online);
        Assert.False(current.IsLinkDead);
        Assert.Equal(position, (current.Character.Area, current.Character.X, current.Character.Y, current.Character.TownRoom));
        Assert.Equal("Observer", current.FollowTarget);
        Assert.Equal("preserved-target", current.LastTarget);
        Assert.Equal(321, current.Character.Gold);

        // The new connection still controls the character after the old one shuts down.
        await other.Send(new { op = "cmd", text = "tell MobileHero after-takeover" });
        await second.Wait(m => HasText(m, "after-takeover"));
        await other.Sync();
        Assert.DoesNotContain(other.All(), m => HasText(m, "MobileHero left the world.") || HasText(m, "MobileHero lost connection."));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dropped_web_connection_stays_linkdead_and_replays_missed_messages(bool remember)
    {
        await using var host = await Start();
        using var first = await Client.Open(host);
        await first.Login("PocketHero", remember);
        using var other = await Client.Open(host);
        await other.Login("Watcher");
        var player = host.World.GetPlayer("PocketHero")!;

        first.Abort();
        await Until(() => player.IsLinkDead);
        Assert.True(player.Online);
        Assert.Equal(600, player.LinkDeadGraceSeconds);

        await other.Send(new { op = "cmd", text = "tell PocketHero missed-while-backgrounded" });
        await other.Send(new { op = "cmd", text = "who" });
        await other.Wait(m => HasText(m, "PocketHero"));
        await other.Sync();

        using var second = await Client.Open(host);
        var auth = await second.Resume(first);
        Assert.True(auth.GetProperty("ok").GetBoolean());
        var missed = await second.Wait(m => HasText(m, "missed-while-backgrounded"));
        Assert.True(missed.GetProperty("seq").GetInt64() > first.LastSeq);
        await second.Sync();
        Assert.False(player.IsLinkDead);
        Assert.True(player.Online);
        Assert.Single(second.All(), m => HasText(m, "missed-while-backgrounded"));
        Assert.All(second.All().Where(m => Type(m) == "text" && m.TryGetProperty("seq", out _)),
            m => Assert.True(m.GetProperty("seq").GetInt64() > first.LastSeq));
        Assert.DoesNotContain(other.All(), m => HasText(m, "PocketHero left the world.") || HasText(m, "PocketHero lost connection."));

        // Invalid credentials cannot take over the character or receive its output.
        using var attacker = await Client.Open(host);
        await attacker.Send(new { op = "resume", token = new string('0', 64), replay = true, session = second.Session, lastSeq = 0 });
        var denied = await attacker.Wait(m => Type(m) == "auth");
        Assert.False(denied.GetProperty("ok").GetBoolean());
        Assert.True(denied.GetProperty("clearToken").GetBoolean());
        Assert.False(second.Closed);
        Assert.DoesNotContain(attacker.All(), m => HasText(m, "missed-while-backgrounded"));

        // Explicit logout still removes the character immediately.
        await second.Send(new { op = "cmd", text = "quit" });
        await second.Wait(m => Type(m) == "loggedOut");
        await Until(() => !player.Online);
    }

    [Fact]
    public async Task Web_linkdead_expires_after_configured_grace()
    {
        await using var host = await Start(grace: 1);
        using var first = await Client.Open(host);
        await first.Login("ExpiringHero");
        var player = host.World.GetPlayer("ExpiringHero")!;
        first.Abort();
        await Until(() => player.IsLinkDead);
        await Until(() => !player.Online);

        using var second = await Client.Open(host);
        var auth = await second.Resume(first);
        Assert.True(auth.GetProperty("ok").GetBoolean());
        Assert.False(auth.GetProperty("restored").GetBoolean());
        Assert.NotEqual(first.Session, second.Session);
    }

    [Fact]
    public void Extended_web_grace_does_not_change_default_linkdead_grace()
    {
        var clock = new ManualGameClock(1000);
        var world = new GameWorld(new WorldState(502, clock));
        Assert.True(world.Join(Character.CreateNew("WebHero")).Ok);
        Assert.True(world.Join(Character.CreateNew("TelnetHero")).Ok);
        world.MarkLinkDead("WebHero");
        world.GetPlayer("WebHero")!.LinkDeadGraceSeconds = 600;
        world.MarkLinkDead("TelnetHero");

        clock.Advance(121_000);
        world.TickCombat();
        Assert.True(world.GetPlayer("WebHero")!.Online);
        Assert.False(world.GetPlayer("TelnetHero")!.Online);

        clock.Advance(480_000);
        world.TickCombat();
        Assert.False(world.GetPlayer("WebHero")!.Online);
    }
}
