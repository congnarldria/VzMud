using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class IgnoreWordTests
{
    private static string Text(CommandResult result) => string.Join(((char)10).ToString(), result.Messages.Select(m => ColorMarkup.Strip(m.Text)));

    private static GameWorld World()
    {
        var w = new GameWorld(771);
        w.Join(Character.CreateNew("Alice"));
        w.Join(Character.CreateNew("Bob"));
        w.Join(Character.CreateNew("Carol"));
        return w;
    }

    private static bool Dropped(GameWorld world, string recipient, GameMessage message)
    {
        return IgnoreFilter.ShouldDrop(world.GetPlayer(recipient)!.Character, message,
            world.Admins.Contains(message.Sender));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void Commands_add_remove_list_and_clear_words(string lang)
    {
        var w = new GameWorld(772);
        var c = Character.CreateNew("Alice");
        c.Lang = lang;
        w.Join(c);
        Assert.Contains("ignore", Text(w.ExecuteText("Alice", "ignore")));
        Assert.True(w.ExecuteText("Alice", "ignore Buy Now").Ok);
        Assert.True(w.ExecuteText("Alice", "ignore 廣告").Ok);
        Assert.True(w.ExecuteText("Alice", "IGNORE buy now").Ok);
        Assert.Equal(new[] { "Buy Now", "廣告" }, c.IgnoredWords);

        var list = Text(w.ExecuteText("Alice", "ignore"));
        Assert.Contains("Buy Now", list);
        Assert.Contains("廣告", list);

        Assert.True(w.ExecuteText("Alice", "unignore BUY NOW").Ok);
        Assert.Equal(new[] { "廣告" }, c.IgnoredWords);
        Assert.False(w.ExecuteText("Alice", "unignore missing").Ok);
        Assert.False(w.ExecuteText("Alice", "unignore").Ok);

        w.ExecuteText("Alice", "ignore quiet on");
        Assert.True(c.IgnoreQuiet);
        w.ExecuteText("Alice", "ignore quiet off");
        Assert.False(c.IgnoreQuiet);
        Assert.Single(c.IgnoredWords);

        Assert.True(w.ExecuteText("Alice", "unignore all").Ok);
        Assert.Empty(c.IgnoredWords);

        foreach (var topic in new[] { "help", "help ignore", "help unignore", "help social" })
            Assert.Contains("unignore all", Text(w.ExecuteText("Alice", topic)));
        if (lang == "zh-TW")
            Assert.Contains("遮蔽", Text(w.ExecuteText("Alice", "help ignore")));
    }

    [Fact]
    public void List_enforces_entry_and_length_limits()
    {
        var w = World();
        Assert.False(w.ExecuteText("Alice", "ignore " + new string('x', IgnoreFilter.MaxLength + 1)).Ok);
        Assert.False(w.ExecuteText("Alice", "ignore bad" + ColorMarkup.Start + "system" + ColorMarkup.Mid).Ok);
        Assert.True(w.ExecuteText("Alice", "ignore " + new string('x', IgnoreFilter.MaxLength)).Ok);
        for (var i = 1; i < IgnoreFilter.MaxWords; i++)
            Assert.True(w.ExecuteText("Alice", "ignore word" + i).Ok);
        Assert.False(w.ExecuteText("Alice", "ignore overflow").Ok);
        Assert.Equal(IgnoreFilter.MaxWords, w.GetPlayer("Alice")!.Character.IgnoredWords.Count);

        w.ExecuteText("Alice", "unignore all");
        w.ExecuteText("Alice", "ignore all");
        w.ExecuteText("Alice", "ignore other");
        w.ExecuteText("Alice", "unignore -- all");
        Assert.Equal(new[] { "other" }, w.GetPlayer("Alice")!.Character.IgnoredWords);
    }

    [Theory]
    [InlineData("say")]
    [InlineData("chat")]
    [InlineData("tell Alice")]
    [InlineData("emote")]
    [InlineData("ptell")]
    public void Other_players_chat_drops_the_entire_multiline_message(string command)
    {
        var w = World();
        if (command == "ptell")
        {
            w.ExecuteText("Bob", "invite Alice");
            w.ExecuteText("Alice", "accept");
        }
        w.ExecuteText("Alice", "ignore spam");
        var newline = ((char)10).ToString();
        var body = "first harmless line" + newline + "middle xxSPaMyy line" + newline + "last harmless line";
        var result = w.ExecuteText("Bob", command + " " + body);
        Assert.True(result.Ok, Text(result));

        var received = Assert.Single(result.Messages.Where(m =>
            (m.Scope == MessageScope.Party || string.Equals(m.ActorName, "Alice", StringComparison.OrdinalIgnoreCase)) &&
            m.Text.Contains("middle")));
        Assert.True(Dropped(w, "Alice", received));

        foreach (var own in result.Messages.Where(m => m.ActorName == "Bob" && m.Scope == MessageScope.Self))
            Assert.False(IgnoreFilter.ShouldDrop(new Character { Name = "Bob", IgnoredWords = new List<string> { "spam" } }, own, false));
    }

    [Fact]
    public void Matching_is_visible_case_insensitive_substring_and_supports_chinese()
    {
        var words = new[] { "Sale", "買東西" };
        Assert.True(IgnoreFilter.Matches(words, "This is a WHOLEsale offer"));
        Assert.True(IgnoreFilter.Matches(words, "歡迎大家來買東西吧"));
        Assert.True(IgnoreFilter.Matches(words, ColorMarkup.Wrap("item", "SA") + ColorMarkup.Wrap("npc", "LE")));
        Assert.False(IgnoreFilter.Matches(words, ColorMarkup.Wrap("item", "normal")));
        Assert.False(IgnoreFilter.Matches(new[] { "item" }, ColorMarkup.Wrap("item", "normal")));
        Assert.False(IgnoreFilter.Matches(words, "hello"));

        var w = World();
        w.ExecuteText("Alice", "ignore 買東西");
        w.GetPlayer("Alice")!.Character.Lang = "zh-TW";
        var incoming = w.ExecuteText("Bob", "chat 快來買東西吧").Messages.Single(m => m.ActorName == "Alice");
        Assert.True(Dropped(w, "Alice", incoming));

        w.ExecuteText("Alice", "tell Bob hello");
        var reply = w.ExecuteText("Bob", "reply 請買東西").Messages.Single(m => m.ActorName == "Alice" && m.Text.Contains("請買東西"));
        Assert.True(Dropped(w, "Alice", reply));
    }

    [Fact]
    public void Own_commands_system_notices_and_admin_tells_are_protected()
    {
        var w = World();
        foreach (var word in new[] { "Alice", "Bob", "e", "a", "的", "你", "spam" })
            w.ExecuteText("Alice", "ignore " + word);

        foreach (var command in new[] { "look", "inventory", "score", "ignore", "help", "say spam from Alice", "chat spam from Alice" })
        {
            var result = w.ExecuteText("Alice", command);
            var own = result.Messages.Where(m => m.Scope == MessageScope.Self && m.ActorName == "Alice").ToList();
            Assert.NotEmpty(own);
            Assert.All(own, m => Assert.False(Dropped(w, "Alice", m), command + ": " + m.Text));
        }

        w.Admins.Add("Bob");
        var tell = w.ExecuteText("Bob", "tell Alice spam notice").Messages.Single(m => m.ActorName == "Alice" && m.IsTell);
        Assert.False(Dropped(w, "Alice", tell));
        var ordinary = w.ExecuteText("Carol", "tell Alice spam notice").Messages.Single(m => m.ActorName == "Alice" && m.IsTell);
        Assert.True(Dropped(w, "Alice", ordinary));

        var system = new GameMessage { ActorName = "Bob", Text = "[System] spam", Scope = MessageScope.All };
        Assert.False(Dropped(w, "Alice", system));

        var join = w.Join(Character.CreateNew("Dave"));
        Assert.All(join.Messages.Where(m => m.ActorName == "Dave" && m.Scope == MessageScope.Self),
            m => Assert.False(m.Filterable));
    }

    [Fact]
    public void Combat_is_protected_for_participants_and_filterable_for_other_party_members()
    {
        var w = World();
        w.ExecuteText("Bob", "invite Alice");
        w.ExecuteText("Alice", "accept");
        w.ExecuteText("Bob", "invite Carol");
        w.ExecuteText("Carol", "accept");

        var alice = w.GetPlayer("Alice")!;
        var battle = new BattleState { Id = "ignore-battle" };
        battle.PartyNames.AddRange(new[] { "Alice", "Bob", "Carol" });
        var attacker = new BattleUnit { Id = "Bob", OwnerPlayerName = "Bob", Hp = 100, MaxHp = 100 };
        var defender = new BattleUnit { Id = "monster", Hp = 1000, MaxHp = 1000 };
        battle.Units.Add(attacker);
        battle.Units.Add(defender);
        var result = new CommandResult();
        var method = typeof(GameWorld).GetMethod("BroadcastAttack", BindingFlags.Instance | BindingFlags.NonPublic)!;
        lock (w.State.Sync) method.Invoke(w, new object[] { result, battle, attacker, defender });

        alice.Character.IgnoredWords.Add("a");
        var bob = w.GetPlayer("Bob")!.Character;
        bob.IgnoredWords.Add("a");
        var forBob = result.Messages.Where(m => m.ActorName == "Bob").ToList();
        Assert.NotEmpty(forBob);
        Assert.All(forBob, m => Assert.False(Dropped(w, "Bob", m)));

        var forAlice = result.Messages.Where(m => m.ActorName == "Alice").ToList();
        Assert.NotEmpty(forAlice);
        Assert.All(forAlice, m => Assert.True(m.Filterable));

        // Attacks directed at Alice herself are always visible to her.
        var victim = new BattleUnit { Id = "Alice", OwnerPlayerName = "Alice", Hp = 1000, MaxHp = 1000 };
        battle.Units.Add(victim);
        var second = new CommandResult();
        lock (w.State.Sync) method.Invoke(w, new object[] { second, battle, attacker, victim });
        Assert.All(second.Messages.Where(m => m.ActorName == "Alice"), m => Assert.False(m.Filterable));
    }

    [Fact]
    public void Ambient_messages_are_filterable()
    {
        var w = World();
        var content = new ContentFolderStore(RepoContent()).Load();
        w.ApplyContent(content);
        var world = w.State.Content.World!;
        world.AmbientChance = 1;
        world.AmbientIntervalMs = 1000;
        world.Ambient = new Dictionary<string, List<BilingualText>>
        {
            ["town"] = new List<BilingualText> { new BilingualText { En = "A distant spam bell rings.", Zh = "遠方傳來廣告鐘聲。" } }
        };
        w.ExecuteText("Alice", "ignore spam");
        var result = new CommandResult();
        typeof(GameWorld).GetMethod("TickAmbient", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w, new object[] { result });
        typeof(GameWorld).GetField("_lastAmbientMs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(w, -100000L);
        result.Messages.Clear();
        typeof(GameWorld).GetMethod("TickAmbient", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w, new object[] { result });
        var ambient = Assert.Single(result.Messages.Where(m => m.ActorName == "Alice"));
        Assert.True(Dropped(w, "Alice", ambient));
    }

    private static string RepoContent()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "content");
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-ignore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task Telnet_filters_messages_and_settings_survive_relogin_and_restart()
    {
        var dir = TempDir();
        var bridge = Path.Combine(dir, "bridge");
        Directory.CreateDirectory(bridge);
        ServerLaunchOptions Launch() => new ServerLaunchOptions { BridgeDir = bridge };

        await using (var host = new GameServerHost(0, 0, dir, seed: 773, launch: Launch()))
        {
            await host.StartAsync();
            using var a = new TelnetTestClient();
            using var b = new TelnetTestClient();
            await a.ConnectAsync("127.0.0.1", host.TelnetPort);
            await b.ConnectAsync("127.0.0.1", host.TelnetPort);
            await a.LoginAsync("Alice", "password-a");
            await b.LoginAsync("Bob", "password-b");

            await a.SendAsync("ignore spam");
            await a.WaitForAsync("Now ignoring: spam");
            await a.SendAsync("ignore 廣告");
            await a.WaitForAsync("Now ignoring: 廣告");

            await b.SendAsync("say hidden-say SPAM");
            await b.SendAsync("chat hidden-chat 大廣告");
            await b.SendAsync("tell Alice hidden-tell spam");
            await b.SendAsync("emote hidden-emote SpAm");
            await b.SendAsync("say visible-barrier-one");
            var got = await a.WaitForAsync("visible-barrier-one");
            Assert.DoesNotContain("hidden-say", got);
            Assert.DoesNotContain("hidden-chat", got);
            Assert.DoesNotContain("hidden-tell", got);
            Assert.DoesNotContain("hidden-emote", got);
            Assert.Contains("(Filtered 1 message)", got);

            // Deliver one multiline message and protected notices through the real server path.
            var nl = ((char)10).ToString();
            var delivery = new CommandResult();
            delivery.Add("Alice", "multiline-start" + nl + "multiline-SPAM" + nl + "multiline-end");
            delivery.Messages[delivery.Messages.Count - 1].MarkFilterable("Bob");
            delivery.Add("Alice", ColorMarkup.Wrap("system", "system-spam-protected"), MessageScope.All);
            delivery.Add("Alice", "death-spam-warning-protected");
            var method = typeof(GameServerHost).GetMethod("DeliverAsync", Private)!;
            await (Task)method.Invoke(host, new object[] { delivery, CancellationToken.None })!;

            var bridgeField = typeof(GameServerHost).GetField("_bridge", Private)!;
            if (bridgeField.GetValue(host) == null)
                bridgeField.SetValue(host, new BridgeService(bridge, null, _ => { }));
            File.AppendAllText(Path.Combine(bridge, "inbox.jsonl"),
                JsonSerializer.Serialize(new { player = "Alice", from = "Bob", text = "bridge-hidden spam" }) + nl +
                JsonSerializer.Serialize(new { player = "Alice", from = "VzGame", replyTo = "ask1", text = "bridge-reply spam" }) + nl);
            await a.WaitForAsync("bridge-reply spam");

            var world = (IGameWorld)typeof(GameServerHost).GetField("_world", Private)!.GetValue(host)!;
            world.Admins.Add("Bob");
            await b.SendAsync("tell Alice admin-tell spam");
            await a.WaitForAsync("admin-tell spam");

            await a.SendAsync("say my-own spam");
            await a.WaitForAsync("my-own spam");
            await a.SendAsync("ignore quiet on");
            got = await a.WaitForAsync("Filtered messages will be hidden silently.");

            Assert.DoesNotContain("multiline-start", got);
            Assert.DoesNotContain("multiline-SPAM", got);
            Assert.DoesNotContain("multiline-end", got);
            Assert.DoesNotContain("bridge-hidden", got);
            Assert.Contains("system-spam-protected", got);
            Assert.Contains("death-spam-warning-protected", got);
            Assert.Equal(1, got.Split("(Filtered ").Length - 1);

            await a.SendAsync("ignore quiet off");
            await a.WaitForAsync("A brief filtered-message counter will be shown.");
            await a.SendAsync("ignore quiet on");
            await Task.Delay(200);
            await a.SendAsync("quit");
            await a.WaitForAsync("Goodbye");

            using var again = new TelnetTestClient();
            await again.ConnectAsync("127.0.0.1", host.TelnetPort);
            await again.LoginAsync("Alice", "password-a");
            await again.SendAsync("ignore");
            var listed = await again.WaitForAsync("廣告");
            Assert.Contains("spam", listed);
            await again.SendAsync("quit");
            await again.WaitForAsync("Goodbye");
        }

        await using var restarted = new GameServerHost(0, 0, dir, seed: 774, launch: Launch());
        await restarted.StartAsync();
        using var final = new TelnetTestClient();
        await final.ConnectAsync("127.0.0.1", restarted.TelnetPort);
        await final.LoginAsync("Alice", "password-a");
        await final.SendAsync("ignore");
        var after = await final.WaitForAsync("廣告");
        Assert.Contains("Ignored words (2/50)", after);
        var restartedWorld = (IGameWorld)typeof(GameServerHost).GetField("_world", Private)!.GetValue(restarted)!;
        Assert.True(restartedWorld.GetPlayer("Alice")!.Character.IgnoreQuiet);
    }

    private sealed class SocketClient : IDisposable
    {
        private readonly ClientWebSocket _ws = new ClientWebSocket();
        public List<JsonElement> Received { get; } = new List<JsonElement>();
        private Task? _loop;

        public async Task Connect(int port, string name)
        {
            await _ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/ws"), CancellationToken.None);
            _loop = Task.Run(async () =>
            {
                var buffer = new byte[16384];
                try
                {
                    while (_ws.State == WebSocketState.Open)
                    {
                        using var ms = new MemoryStream();
                        WebSocketReceiveResult r;
                        do
                        {
                            r = await _ws.ReceiveAsync(buffer, CancellationToken.None);
                            if (r.MessageType == WebSocketMessageType.Close) return;
                            ms.Write(buffer, 0, r.Count);
                        } while (!r.EndOfMessage);
                        using var doc = JsonDocument.Parse(ms.ToArray());
                        lock (Received) Received.Add(doc.RootElement.Clone());
                    }
                }
                catch (WebSocketException) { }
                catch (ObjectDisposedException) { }
                catch (OperationCanceledException) { }
            });
            await Wait(m => Type(m) == "hello");
            await Send(new { op = "login", name, password = "password-web" });
            await Wait(m => Type(m) == "state");
        }

        public static string Type(JsonElement m) => m.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";

        public async Task Send(object value) =>
            await _ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)), WebSocketMessageType.Text, true, CancellationToken.None);

        public Task Command(string text) => Send(new { op = "cmd", text });

        public async Task<JsonElement> Wait(Func<JsonElement, bool> predicate)
        {
            var until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until)
            {
                lock (Received)
                {
                    foreach (var m in Received)
                        if (predicate(m)) return m;
                }
                await Task.Delay(50);
            }
            throw new TimeoutException("Web message not received.");
        }

        public List<JsonElement> Snapshot()
        {
            lock (Received) return Received.ToList();
        }

        public void Dispose() => _ws.Dispose();
    }

    [Fact]
    public async Task Web_chat_history_and_state_respect_ignored_words()
    {
        int port;
        using (var p = new TcpListener(IPAddress.Loopback, 0)) { p.Start(); port = ((IPEndPoint)p.LocalEndpoint).Port; }
        var dir = TempDir();
        await using var host = new GameServerHost(0, 0, dir, seed: 775, launch: new ServerLaunchOptions
        {
            WebPort = port, WebBind = "127.0.0.1", BridgeDir = Path.Combine(dir, "bridge")
        });
        Directory.CreateDirectory(Path.Combine(dir, "bridge"));
        await host.StartAsync();

        using (var a = new SocketClient())
        using (var b = new SocketClient())
        {
            await a.Connect(port, "Alice");
            await b.Connect(port, "Bob");
            await a.Command("ignore spam");
            var state = await a.Wait(m => SocketClient.Type(m) == "state" &&
                m.GetProperty("play").GetProperty("ignoredWords").GetArrayLength() == 1);
            Assert.Equal("spam", state.GetProperty("play").GetProperty("ignoredWords")[0].GetString());

            await b.Command("chat web-hidden SPAM");
            await b.Command("chat web-visible");
            await a.Wait(m => SocketClient.Type(m) == "chat" && m.GetProperty("message").GetProperty("text").GetString() == "web-visible");
            Assert.DoesNotContain(a.Snapshot(), m =>
                (SocketClient.Type(m) == "chat" || SocketClient.Type(m) == "text") &&
                m.GetRawText().Contains("web-hidden"));

            await a.Command("chat my-web spam");
            await a.Wait(m => SocketClient.Type(m) == "chat" && m.GetProperty("message").GetProperty("text").GetString() == "my-web spam");
            await a.Command("quit");
            await Task.Delay(300);
        }

        using var again = new SocketClient();
        await again.Connect(port, "Alice");
        var history = await again.Wait(m => SocketClient.Type(m) == "chatHistory");
        var texts = history.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()).ToList();
        Assert.Contains("web-visible", texts);
        Assert.Contains("my-web spam", texts);
        Assert.DoesNotContain("web-hidden SPAM", texts);
    }
}
