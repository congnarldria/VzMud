using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    /// <summary>
    /// 同時聽 telnet 文字埠與 JSON Lines 結構化埠。
    /// 遊戲邏輯只存在 GameWorld；此處負責連線、登入、存檔與廣播。
    /// </summary>
    public sealed class GameServerHost : IAsyncDisposable
    {
        private IGameWorld _world;
        private readonly WorldState _state;
        private readonly RulesLoader _rules;
        private readonly object _worldSync = new object();
        private int _codeReloadPending;
        private readonly AccountStore _store;
        private readonly TcpListener _telnet;
        private readonly TcpListener _json;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly List<ConnectedClient> _clients = new List<ConnectedClient>();
        private readonly object _clientSync = new object();
        private readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        private readonly ServerLaunchOptions? _launch;
        private readonly HashSet<string> _localTrusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private ContentWatcher? _contentWatcher;
        private BridgeService? _bridge;
        private RulesWatcher? _rulesWatcher;

        public GameServerHost(int telnetPort, int jsonPort, string dataDir, int seed = 20261231, int combatIntervalMs = GameConstants.DefaultCombatIntervalMs, bool aggro = false, ServerLaunchOptions? launch = null)
        {
            _launch = launch;
            _state = new WorldState(seed, combatIntervalMs: combatIntervalMs, aggro: aggro);
            _rules = new RulesLoader();
            _world = _rules.Load(_state);
            _store = new AccountStore(dataDir);
            _telnet = new TcpListener(IPAddress.Any, telnetPort);
            _json = new TcpListener(IPAddress.Any, jsonPort);

            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var key = Environment.GetEnvironmentVariable("MUD_AI_API_KEY");
            var baseUrl = Environment.GetEnvironmentVariable("MUD_AI_BASE_URL");
            var model = Environment.GetEnvironmentVariable("MUD_AI_MODEL");
            var ai = new AiByokDecisionProvider(http, key, baseUrl, model);
            _world.AiProvider = ai;
            _world.CodeReload = ReloadCodeNow;

            if (launch != null)
            {
                foreach (var name in launch.LocalTrusted) _localTrusted.Add(name);
            }

            if (launch != null && launch.EnableLiveServices)
            {
                foreach (var name in launch.Admins) _world.Admins.Add(name);
                foreach (var name in launch.BotPlayers) _world.BotPlayers.Add(name);
                var content = new ContentFolderStore(launch.ContentDir);
                content.SeedIfMissing(ContentPack.CreateBuiltIn());
                _world.ContentStore = content;
                var loaded = content.Load();
                var error = loaded.Validate() ?? _world.ApplyContent(loaded);
                if (error != null)
                {
                    Console.WriteLine("Content load failed: " + error + ". Using built-in content.");
                }

                _contentWatcher = new ContentWatcher(content, () => _world, Console.WriteLine);
                _bridge = new BridgeService(launch.BridgeDir, launch.BotWebhook, Console.WriteLine);
                _world.Bridge = _bridge;
                _world.AdminNotice = text => _ = BroadcastAdminsAsync(text);
            }

            if (_rules.PluginPath != null)
            {
                _rulesWatcher = new RulesWatcher(_rules.PluginPath, () => Interlocked.Exchange(ref _codeReloadPending, 1));
            }
        }

        public int TelnetPort => ((IPEndPoint)_telnet.LocalEndpoint).Port;
        public int JsonPort => ((IPEndPoint)_json.LocalEndpoint).Port;
        public IGameWorld World => _world;
        public WorldState State => _state;
        public int RulesLoadCount => _rules.LoadCount;

        public Task StartAsync()
        {
            _telnet.Start();
            _json.Start();
            _ = AcceptLoopAsync(_telnet, false, _cts.Token);
            _ = AcceptLoopAsync(_json, true, _cts.Token);
            _ = AutoLoopAsync(_cts.Token);
            Console.WriteLine(Loc.F("en", "server.ports", TelnetPort, JsonPort));
            return Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            SaveOnline();
            _cts.Cancel();
            _contentWatcher?.Dispose();
            _rulesWatcher?.Dispose();
            _rules.Dispose();
            _bridge?.Dispose();
            _telnet.Stop();
            _json.Stop();
            await Task.CompletedTask;
        }

        public int OnlineCount
        {
            get
            {
                lock (_worldSync)
                {
                    return _world.OnlineNames().Count;
                }
            }
        }

        public string? ReloadCodeNow()
        {
            lock (_worldSync)
            {
                IGameWorld? next;
                var error = _rules.Reload(_state, out next);
                if (error != null || next == null)
                {
                    var message = "Code reload failed: " + (error ?? "unknown") + ". Keeping the previous code.";
                    Console.WriteLine(message);
                    return error ?? "reload failed";
                }

                _world = next;
                Console.WriteLine("Game code reloaded.");
                return null;
            }
        }

        private void ApplyPendingCodeReload()
        {
            if (Interlocked.Exchange(ref _codeReloadPending, 0) != 1)
            {
                return;
            }

            var error = ReloadCodeNow();
            if (error != null)
            {
                _ = BroadcastAdminsAsync("Code reload failed: " + error + ". Keeping the previous code.");
            }
            else
            {
                _ = BroadcastAdminsAsync("Game code reloaded.");
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            _cts.Dispose();
        }

        private async Task AcceptLoopAsync(TcpListener listener, bool json, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient tcp;
                try
                {
                    tcp = await listener.AcceptTcpClientAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                var remote = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
                _ = Task.Run(() => json ? HandleJsonAsync(tcp, remote, ct) : HandleTelnetAsync(tcp, remote, ct), ct);
            }
        }

        private async Task HandleTelnetAsync(TcpClient tcp, IPAddress? remote, CancellationToken ct)
        {
            using (tcp)
            {
                tcp.NoDelay = true;
                var stream = tcp.GetStream();
                var telnet = new TelnetProtocol(stream);
                var client = new ConnectedClient { Telnet = telnet };
                AddClient(client);
                try
                {
                    await telnet.HandshakeAsync(ct);
                    await telnet.WriteAsync(Loc.T("en", "login.banner"), ct);
                    var name = await PromptAsync(telnet, Loc.T("en", "login.name"), true, ct);
                    if (name == null) return;
                    name = name.Trim();
                    if (name.Length == 0 && LocalLogin.IsLoopback(remote) && _localTrusted.Count == 1)
                    {
                        name = _localTrusted.First();
                    }

                    var trustedLocal = LocalLogin.CanSkipPassword(remote, name, _localTrusted);
                    var password = "";
                    if (!trustedLocal)
                    {
                        var entered = await PromptAsync(telnet, Loc.T("en", "login.password"), false, ct);
                        if (entered == null) return;
                        password = entered;
                    }

                    await telnet.WriteAsync("\r\n", ct);

                    if (!await LoginAsync(client, name, password, trustedLocal, remote, ct))
                    {
                        await telnet.WriteAsync(Loc.T("en", "login.failed") + "\r\n", ct);
                        return;
                    }

                    while (!ct.IsCancellationRequested)
                    {
                        await telnet.WriteAsync("> ", ct);
                        var line = await telnet.ReadLineAsync(true, ct);
                        if (line == null) break;
                        var quit = await ExecuteAndDeliverAsync(client, line, ct);
                        if (quit) break;
                    }
                }
                catch (IOException)
                {
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    await DisconnectAsync(client);
                }
            }
        }

        private async Task HandleJsonAsync(TcpClient tcp, IPAddress? remote, CancellationToken ct)
        {
            using (tcp)
            {
                tcp.NoDelay = true;
                var stream = tcp.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true) { AutoFlush = true, NewLine = "\n" };
                var client = new ConnectedClient { JsonWriter = writer };
                AddClient(client);
                try
                {
                    await writer.WriteLineAsync("{\"type\":\"hello\",\"protocol\":1,\"encoding\":\"utf-8\"}");
                    while (!ct.IsCancellationRequested)
                    {
                        var line = await reader.ReadLineAsync(ct);
                        if (line == null) break;
                        JsonDocument doc;
                        try
                        {
                            doc = JsonDocument.Parse(line);
                        }
                        catch (JsonException)
                        {
                            await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"" + Loc.T("en", "json.bad") + "\"}");
                            continue;
                        }

                        using (doc)
                        {
                            var op = doc.RootElement.TryGetProperty("op", out var opEl) ? opEl.GetString() : "";
                            if (client.PlayerName == null)
                            {
                                if (op != "login")
                                {
                                    await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"" + Loc.T("en", "json.needLogin") + "\"}");
                                    continue;
                                }

                                var name = doc.RootElement.GetProperty("name").GetString() ?? "";
                                var password = doc.RootElement.TryGetProperty("password", out var passwordEl)
                                    ? passwordEl.GetString() ?? ""
                                    : "";
                                var trustedLocal = LocalLogin.CanSkipPassword(remote, name, _localTrusted);
                                if (!await LoginAsync(client, name, password, trustedLocal, remote, ct))
                                {
                                    await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"" + Loc.T("en", "json.loginFailed") + "\"}");
                                    return;
                                }

                                continue;
                            }

                            if (op == "state")
                            {
                                await SendStateAsync(client, ct);
                                continue;
                            }

                            var text = op == "cmd" && doc.RootElement.TryGetProperty("text", out var t)
                                ? t.GetString() ?? ""
                                : line;
                            var quit = await ExecuteAndDeliverAsync(client, text, ct);
                            if (quit) break;
                        }
                    }
                }
                catch (IOException)
                {
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    await DisconnectAsync(client);
                }
            }
        }

        private async Task<bool> LoginAsync(ConnectedClient client, string name, string password, bool trustedLocal, IPAddress? remote, CancellationToken ct)
        {
            Character character;
            string message;
            var ok = trustedLocal
                ? _store.TryTrustedLocalLogin(name, out character, out message)
                : _store.TryLoginOrRegister(name, password, out character, out message);
            if (!ok)
            {
                await SendToAsync(client, message, ct);
                return false;
            }

            if (trustedLocal)
            {
                Console.WriteLine("Trusted local login: " + character.Name + " from " + (remote?.ToString() ?? "unknown") + ".");
            }

            CommandResult join;
            lock (_worldSync)
            {
                join = _world.Join(character);
            }
            if (!join.Ok)
            {
                await DeliverAsync(join, ct);
                return false;
            }

            client.PlayerName = character.Name;
            await SendToAsync(client, message, ct);
            await DeliverAsync(join, ct);
            await DeliverBridgeAsync(character.Name, ct);
            await BroadcastStatesAsync(ct);
            return true;
        }

        private async Task<bool> ExecuteAndDeliverAsync(ConnectedClient client, string line, CancellationToken ct)
        {
            if (client.PlayerName == null)
            {
                return true;
            }

            CommandResult result;
            lock (_worldSync)
            {
                result = _world.ExecuteText(client.PlayerName, line);
            }
            SaveOnline();
            await DeliverAsync(result, ct);
            await BroadcastStatesAsync(ct);
            if (result.Disconnect)
            {
                CommandResult leave;
                lock (_worldSync)
                {
                    leave = _world.Leave(client.PlayerName);
                }
                SaveNamed(client.PlayerName);
                await DeliverAsync(leave, ct);
                client.PlayerName = null;
                return true;
            }

            return false;
        }

        private async Task AutoLoopAsync(CancellationToken ct)
        {
            var lastAuto = DateTime.UtcNow;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(250, ct);
                    ApplyPendingCodeReload();
                    CommandResult combat;
                    lock (_worldSync)
                    {
                        combat = _world.TickCombat();
                    }
                    if (combat.Messages.Count > 0)
                    {
                        SaveOnline();
                        await DeliverAsync(combat, ct);
                        await BroadcastStatesAsync(ct);
                    }

                    if ((DateTime.UtcNow - lastAuto).TotalMilliseconds >= 1200)
                    {
                        lastAuto = DateTime.UtcNow;
                        CommandResult tick;
                        lock (_worldSync)
                        {
                            tick = _world.TickAuto();
                        }
                        if (tick.Messages.Count > 0)
                        {
                            SaveOnline();
                            await DeliverAsync(tick, ct);
                            await BroadcastStatesAsync(ct);
                        }
                    }

                    await DeliverBridgeInboxAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task DeliverAsync(CommandResult result, CancellationToken ct)
        {
            foreach (var msg in result.Messages)
            {
                var text = msg.Text;
                if (!result.Ok && msg.Scope == MessageScope.Self && text.IndexOf(ColorMarkup.Start) < 0)
                {
                    text = ColorMarkup.Wrap("error", text);
                }

                foreach (var target in ResolveTargets(msg))
                {
                    await SendToAsync(target, text, ct);
                }
            }
        }

        private List<ConnectedClient> ResolveTargets(GameMessage msg)
        {
            lock (_clientSync)
            {
                var online = _clients.Where(c => c.PlayerName != null).ToList();
                switch (msg.Scope)
                {
                    case MessageScope.All:
                        return online;
                    case MessageScope.Party:
                    {
                        var actor = _world.GetPlayer(msg.ActorName);
                        return online.Where(c =>
                        {
                            if (c.PlayerName == msg.ActorName) return false;
                            var p = _world.GetPlayer(c.PlayerName!);
                            if (actor == null || p == null) return false;
                            if (actor.PartyId != null) return actor.PartyId == p.PartyId;
                            return false;
                        }).ToList();
                    }
                    case MessageScope.Tile:
                    {
                        var actor = _world.GetPlayer(msg.ActorName);
                        return online.Where(c =>
                        {
                            var p = _world.GetPlayer(c.PlayerName!);
                            return actor != null && p != null && SamePlace(actor, p);
                        }).ToList();
                    }
                    case MessageScope.OthersOnTile:
                    {
                        var actor = _world.GetPlayer(msg.ActorName);
                        return online.Where(c =>
                        {
                            if (c.PlayerName == msg.ActorName) return false;
                            var p = _world.GetPlayer(c.PlayerName!);
                            return actor != null && p != null && SamePlace(actor, p);
                        }).ToList();
                    }
                    default:
                        return online.Where(c => string.Equals(c.PlayerName, msg.ActorName, StringComparison.OrdinalIgnoreCase)).ToList();
                }
            }
        }

        private static bool SamePlace(PlayerState a, PlayerState b)
        {
            if (a.Character.Area != b.Character.Area) return false;
            if (a.Character.Area == AreaKind.Town) return a.Character.TownRoom == b.Character.TownRoom;
            return a.Character.X == b.Character.X && a.Character.Y == b.Character.Y;
        }

        private async Task SendToAsync(ConnectedClient client, string text, CancellationToken ct)
        {
            if (client.Telnet != null)
            {
                var colored = text;
                if (client.PlayerName != null)
                {
                    var player = _world.GetPlayer(client.PlayerName);
                    var enabled = player == null || player.Character.ColorEnabled;
                    colored = ColorMarkup.ToAnsi(text, enabled);
                }
                else
                {
                    colored = ColorMarkup.ToAnsi(text, true);
                }

                await client.Telnet.WriteAsync(colored + "\r\n", ct);
            }
            else if (client.JsonWriter != null)
            {
                var payload = JsonSerializer.Serialize(new { type = "log", text = ColorMarkup.Strip(text) }, _jsonOptions);
                await client.JsonWriter.WriteLineAsync(payload);
            }
        }

        private async Task SendStateAsync(ConnectedClient client, CancellationToken ct)
        {
            if (client.PlayerName == null || client.JsonWriter == null)
            {
                return;
            }

            var snap = _world.BuildSnapshot(client.PlayerName);
            var payload = JsonSerializer.Serialize(new { type = "state", state = snap }, _jsonOptions);
            await client.JsonWriter.WriteLineAsync(payload);
        }

        private async Task BroadcastStatesAsync(CancellationToken ct)
        {
            List<ConnectedClient> jsonClients;
            lock (_clientSync)
            {
                jsonClients = _clients.Where(c => c.JsonWriter != null && c.PlayerName != null).ToList();
            }

            foreach (var c in jsonClients)
            {
                await SendStateAsync(c, ct);
            }
        }

        private async Task DisconnectAsync(ConnectedClient client)
        {
            if (client.PlayerName != null)
            {
                CommandResult leave;
                lock (_worldSync)
                {
                    leave = _world.Leave(client.PlayerName);
                }
                SaveNamed(client.PlayerName);
                try
                {
                    await DeliverAsync(leave, CancellationToken.None);
                }
                catch (IOException)
                {
                }

                client.PlayerName = null;
            }

            RemoveClient(client);
        }

        private async Task DeliverBridgeInboxAsync(CancellationToken ct)
        {
            if (_bridge == null)
            {
                return;
            }

            var online = new HashSet<string>(_world.OnlineNames(), StringComparer.OrdinalIgnoreCase);
            var ready = _bridge.TakeDeliverable(name => online.Contains(name));
            foreach (var msg in ready)
            {
                await SendToPlayerAsync(msg.Player, ColorMarkup.Wrap("bridge", "[VzGame] " + msg.Text), ct);
            }
        }

        private async Task DeliverBridgeAsync(string player, CancellationToken ct)
        {
            if (_bridge == null)
            {
                return;
            }

            foreach (var msg in _bridge.TakeForPlayer(player))
            {
                await SendToPlayerAsync(player, ColorMarkup.Wrap("bridge", "[VzGame] " + msg.Text), ct);
            }
        }

        private async Task BroadcastAdminsAsync(string text)
        {
            try
            {
                foreach (var name in _world.OnlineNames())
                {
                    if (_world.Admins.Contains(name))
                    {
                        await SendToPlayerAsync(name, text, CancellationToken.None);
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private async Task SendToPlayerAsync(string player, string text, CancellationToken ct)
        {
            ConnectedClient? target = null;
            lock (_clientSync)
            {
                target = _clients.FirstOrDefault(c => string.Equals(c.PlayerName, player, StringComparison.OrdinalIgnoreCase));
            }

            if (target != null)
            {
                await SendToAsync(target, text, ct);
            }
        }

        private void SaveOnline()
        {
            foreach (var name in _world.OnlineNames())
            {
                SaveNamed(name);
            }
        }

        private void SaveNamed(string name)
        {
            var c = _world.ExportCharacter(name);
            if (c != null)
            {
                _store.SaveCharacter(c);
            }
        }

        private void AddClient(ConnectedClient client)
        {
            lock (_clientSync) _clients.Add(client);
        }

        private void RemoveClient(ConnectedClient client)
        {
            lock (_clientSync) _clients.Remove(client);
        }

        private static async Task<string?> PromptAsync(TelnetProtocol telnet, string prompt, bool echo, CancellationToken ct)
        {
            await telnet.WriteAsync(prompt, ct);
            return await telnet.ReadLineAsync(echo, ct);
        }

        private sealed class ConnectedClient
        {
            public string? PlayerName { get; set; }
            public TelnetProtocol? Telnet { get; set; }
            public StreamWriter? JsonWriter { get; set; }
        }
    }
}
