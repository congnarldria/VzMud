using Microsoft.AspNetCore.Builder;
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
    public sealed partial class GameServerHost : IAsyncDisposable
    {
        private IGameWorld _world;
        private readonly WorldState _state;
        private readonly RulesLoader _rules;
        private readonly object _worldSync = new object();
        private int _codeReloadPending;
        private readonly AccountStore _store;
        private readonly TcpListener _telnet;
        private readonly TcpListener _json;
        private readonly int _webPort;
        private WebApplication? _webApp;
        private int _webBoundPort;
        private readonly LoginGuard _loginGuard;
        private readonly ConnectionGate _connections;
        private readonly bool _trustLoopback;
        private readonly int _idleTimeoutSec;
        private readonly int _maxMessageBytes;
        private readonly int _maxTelnetLine;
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
        private readonly Dictionary<string, List<string>> _trustedAddresses = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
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
            var telnetBind = BindAddress.Parse(launch?.TelnetBind);
            var jsonBind = BindAddress.Parse(launch?.JsonBind);
            _telnet = new TcpListener(telnetBind, telnetPort);
            _json = new TcpListener(jsonBind, jsonPort);
            _webPort = launch != null ? launch.WebPort : 0;
            _trustLoopback = launch == null || launch.TrustLoopback;
            _idleTimeoutSec = launch != null && launch.IdleTimeoutSec > 0 ? launch.IdleTimeoutSec : 900;
            _maxMessageBytes = launch != null && launch.MaxMessageBytes > 0 ? launch.MaxMessageBytes : 65536;
            _maxTelnetLine = 1024;
            _store.MinPasswordLength = launch != null && launch.MinPasswordLength > 0 ? launch.MinPasswordLength : 8;
            _store.WebTokenDays = launch != null && launch.WebTokenDays > 0 ? launch.WebTokenDays : 30;
            var maxFail = launch != null && launch.LoginMaxFailures > 0 ? launch.LoginMaxFailures : 5;
            var lockSec = launch != null && launch.LoginLockSeconds > 0 ? launch.LoginLockSeconds : 30;
            _loginGuard = new LoginGuard(maxFail, TimeSpan.FromSeconds(lockSec), TimeSpan.FromMinutes(15));
            _connections = new ConnectionGate(launch != null && launch.MaxConnectionsPerIp > 0 ? launch.MaxConnectionsPerIp : 8);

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
                if (launch.TrustedAddresses != null) { foreach (var kv in launch.TrustedAddresses) _trustedAddresses[kv.Key] = new List<string>(kv.Value ?? new List<string>()); }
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
        public int WebPort => _webBoundPort;
        public bool WebHttps => _launch != null && !string.IsNullOrWhiteSpace(_launch.WebCertPath);
        public IGameWorld World => _world;
        public WorldState State => _state;
        public int RulesLoadCount => _rules.LoadCount;

        public async Task StartAsync()
        {
            _telnet.Start();
            _json.Start();
            _ = AcceptLoopAsync(_telnet, false, _cts.Token);
            _ = AcceptLoopAsync(_json, true, _cts.Token);
            if (_webPort > 0)
            {
                await StartWebAsync();
            }

            _ = AutoLoopAsync(_cts.Token);
            Console.WriteLine(Loc.F("en", "server.ports", TelnetPort, JsonPort));
            if (_webBoundPort > 0)
            {
                Console.WriteLine(Loc.F("en", "server.web", WebPort));
            }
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
            if (_webApp != null)
            {
                _webApp.StopAsync().GetAwaiter().GetResult();
                _webApp.DisposeAsync().AsTask().GetAwaiter().GetResult();
                _webApp = null;
            }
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
                if (!_connections.TryEnter(remote))
                {
                    Console.WriteLine("Connection refused: too many connections from " + (remote?.ToString() ?? "unknown") + ".");
                    tcp.Close();
                    continue;
                }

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
                var client = new ConnectedClient { Telnet = telnet, Tcp = tcp, Remote = remote };
                AddClient(client);
                try
                {
                    await telnet.HandshakeAsync(ct);
                    await telnet.WriteAsync(Loc.F("en", "login.banner", _store.MinPasswordLength), ct);
                    var name = await PromptAsync(telnet, Loc.T("en", "login.name"), true, ct);
                    if (name == null) return;
                    name = name.Trim();
                    if (name.Length == 0)
                    {
                        var byIp = LocalLogin.FindTrustedNameForAddress(remote, _trustedAddresses);
                        if (!string.IsNullOrEmpty(byIp)) name = byIp;
                        else if (_trustLoopback && LocalLogin.IsLoopback(remote) && _localTrusted.Count == 1) name = _localTrusted.First();
                    }

                    var trustedByIp = LocalLogin.IsTrustedAddress(remote, name, _trustedAddresses);
                    var trustedLocal = trustedByIp || LocalLogin.CanSkipPassword(remote, name, _localTrusted, _trustLoopback, true);
                    if (trustedByIp) Console.WriteLine("Trusted device login (telnet): " + name + " from " + (remote?.ToString() ?? "unknown") + ".");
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
                        var promptLine = client.PlayerName != null ? _world.FormatPrompt(client.PlayerName) : "";
                        await telnet.WriteAsync(string.IsNullOrEmpty(promptLine) ? "> " : promptLine + " > ", ct);
                        var line = await ReadIdleAsync(() => telnet.ReadLineAsync(true, ct), ct);
                        if (line == null) break;
                        if (line.Length > _maxTelnetLine)
                        {
                            await telnet.WriteAsync(Loc.T("en", "error.tooLong") + "\r\n", ct);
                            break;
                        }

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
                    _connections.Leave(remote);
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
                var client = new ConnectedClient { JsonWriter = writer, Tcp = tcp, Remote = remote };
                AddClient(client);
                try
                {
                    await writer.WriteLineAsync("{\"type\":\"hello\",\"protocol\":1,\"encoding\":\"utf-8\"}");
                    while (!ct.IsCancellationRequested)
                    {
                        var line = await ReadIdleAsync(() => reader.ReadLineAsync(ct).AsTask(), ct);
                        if (line == null) break;
                        if (Encoding.UTF8.GetByteCount(line) > _maxMessageBytes)
                        {
                            await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"message too large\"}");
                            break;
                        }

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
                                if (op == "token")
                                {
                                    var tok = doc.RootElement.TryGetProperty("token", out var tokEl) ? tokEl.GetString() ?? "" : "";
                                    if (!await LoginByTokenAsync(client, tok, remote, ct))
                                    {
                                        await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"" + Loc.T("en", "json.loginFailed") + "\"}");
                                        return;
                                    }
                                    continue;
                                }

                                if (op != "login")
                                {
                                    await writer.WriteLineAsync("{\"type\":\"error\",\"text\":\"" + Loc.T("en", "json.needLogin") + "\"}");
                                    continue;
                                }

                                var name = doc.RootElement.GetProperty("name").GetString() ?? "";
                                var password = doc.RootElement.TryGetProperty("password", out var passwordEl)
                                    ? passwordEl.GetString() ?? ""
                                    : "";
                                if (!await LoginAsync(client, name, password, false, remote, ct))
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
                    _connections.Leave(remote);
                    await DisconnectAsync(client);
                }
            }
        }

        private async Task<bool> LoginAsync(ConnectedClient client, string name, string password, bool trustedLocal, IPAddress? remote, CancellationToken ct)
        {
            if (!trustedLocal && _loginGuard.IsBlocked(remote, name, out var wait))
            {
                Console.WriteLine("Login blocked for " + (remote?.ToString() ?? "unknown") + " / " + name + ", retry in " + (int)Math.Ceiling(wait.TotalSeconds) + "s.");
                await SendToAsync(client, Loc.T("en", "login.locked"), ct);
                return false;
            }

            Character character;
            string message;
            var ok = trustedLocal
                ? _store.TryTrustedLocalLogin(name, out character, out message)
                : _store.TryLoginOrRegister(name, password, out character, out message);
            if (!ok)
            {
                if (!trustedLocal)
                {
                    _loginGuard.Fail(remote, name);
                }

                await SendToAsync(client, message, ct);
                return false;
            }

            if (!trustedLocal)
            {
                _loginGuard.Success(remote, name);
            }

            if (trustedLocal)
            {
                Console.WriteLine("Trusted local login: " + character.Name + " from " + (remote?.ToString() ?? "unknown") + ".");
            }

            CommandResult join = await AttachCharacterAsync(client, character);
            if (!join.Ok)
            {
                await DeliverAsync(join, ct);
                return false;
            }

            if (!(client.Staged && client.ResumedStream))
            {
                await SendToAsync(client, message, ct);
            }
            await DeliverAsync(join, ct);
            await DeliverBridgeAsync(character.Name, ct);
            await BroadcastStatesAsync(ct);
            await SendChatHistoryAsync(client, ct);
            return true;
        }

        private async Task<bool> ExecuteAndDeliverAsync(ConnectedClient client, string line, CancellationToken ct)
        {
            if (client.PlayerName == null || client.Replaced)
            {
                return true;
            }

            if (TryHandlePassword(client, line, out var passwordResult))
            {
                await DeliverAsync(passwordResult, ct);
                return false;
            }

            CommandResult result;
            lock (_worldSync)
            {
                if (client.PlayerName == null || client.Replaced) return true;
                result = _world.ExecuteText(client.PlayerName, line);
            }
            SaveOnline();
            await DeliverAsync(result, ct);
            EmitStructuredChatForCommand(client, line, result);
            await BroadcastStatesAsync(ct);
            if (result.Disconnect)
            {
                CommandResult leave;
                string? leaving;
                lock (_worldSync)
                {
                    leaving = client.PlayerName;
                    if (leaving == null || client.Replaced) return true;
                    leave = _world.Leave(leaving);
                    EndWebStream(client);
                    if (client.Web != null) RevokeEphemeralWebTokens(leaving);
                }
                SaveNamed(leaving);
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
                        await MaintainWebSessionsAsync(ct);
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
                    await FlushIgnoreNoticesAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Auto loop recovered from error: " + ex.Message);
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
                    await DropOrSendAsync(target, text, FilterGameMessage(target, msg), ct);
                }
            }
        }

        private List<ConnectedClient> ResolveTargets(GameMessage msg)
        {
            lock (_clientSync)
            {
                var online = MessageRecipientsLocked();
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
            if (client.Stream != null)
            {
                var stream = client.Stream;
                var player = _world.GetPlayer(stream.Name);
                var enabled = player == null || player.Character.ColorEnabled;
                var colored = ColorMarkup.ToAnsi(text, enabled);
                var markup = AnnotateForWeb(stream.Name, text, enabled);
                if (stream.Removed)
                {
                    // The final goodbye of an explicit logout still belongs to that connection.
                    if (!client.Replaced && client.Web != null)
                    {
                        await client.Web.SendAsync(JsonSerializer.Serialize(new { type = "text", text = colored }, _jsonOptions), ct);
                    }
                    return;
                }
                RecordWebText(stream, colored, markup);
                return;
            }

            if (client.Replaced) return;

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
            else if (client.Web != null)
            {
                var colored = text;
                string? markup = null;
                if (client.PlayerName != null)
                {
                    var player = _world.GetPlayer(client.PlayerName);
                    var enabled = player == null || player.Character.ColorEnabled;
                    colored = ColorMarkup.ToAnsi(text, enabled);
                    markup = AnnotateForWeb(client.PlayerName, text, enabled);
                }
                else
                {
                    colored = ColorMarkup.ToAnsi(text, true);
                }

                var payload = markup != null && markup != colored
                    ? JsonSerializer.Serialize(new { type = "text", text = colored, markup }, _jsonOptions)
                    : JsonSerializer.Serialize(new { type = "text", text = colored }, _jsonOptions);
                await client.Web.SendAsync(payload, ct);
            }
        }

        private async Task SendStateAsync(ConnectedClient client, CancellationToken ct)
        {
            var playerName = client.PlayerName;
            if (playerName == null || client.Replaced)
            {
                return;
            }

            MinimapSnapshot snap;
            PlayContext play;
            lock (_worldSync)
            {
                snap = _world.BuildSnapshot(playerName);
                if (client.Web != null && _world is IWebTownMap townWorld)
                    townWorld.AttachWebTownMap(playerName, snap);
                play = _world.BuildPlayContext(playerName);
                FillIgnoreState(playerName, play);
                if (client.Web != null && _world is IWebEntityWorld entities)
                    entities.AttachWebEntities(playerName, play);
            }

            if (client.JsonWriter != null)
            {
                var payload = JsonSerializer.Serialize(new { type = "state", state = snap, play }, _jsonOptions);
                await client.JsonWriter.WriteLineAsync(payload);
            }
            else if (client.Web != null)
            {
                var payload = JsonSerializer.Serialize(new { type = "state", state = snap, play }, _jsonOptions);
                await client.Web.SendAsync(payload, ct);
            }
        }

        private async Task BroadcastStatesAsync(CancellationToken ct)
        {
            List<ConnectedClient> jsonClients;
            lock (_clientSync)
            {
                jsonClients = _clients.Where(c => (c.JsonWriter != null || c.Web != null) && c.PlayerName != null).ToList();
            }

            foreach (var c in jsonClients)
            {
                await SendStateAsync(c, ct);
            }
        }

        private async Task DisconnectAsync(ConnectedClient client)
        {
            CommandResult? leave = null;
            var detached = false;
            lock (_worldSync)
            {
                var name = client.PlayerName;
                if (name != null && !client.Replaced)
                {
                    var player = _world.GetPlayer(name);
                    if (client.Web != null && client.Stream != null && !client.Stream.Removed &&
                        !_cts.IsCancellationRequested && player != null && player.Online)
                    {
                        // A dropped web connection is not a logout. Keep the character in place.
                        _world.MarkLinkDead(name);
                        lock (_state.Sync) player.LinkDeadGraceSeconds = WebLinkDeadSeconds;
                        SaveNamed(name);
                        lock (_clientSync)
                        {
                            var stream = client.Stream;
                            stream.Active = null;
                            stream.Detached = true;
                            stream.DetachedAt = _state.Clock.NowMs;
                            stream.Announced = false;
                        }
                        detached = true;
                    }
                    else
                    {
                        leave = _world.Leave(name);
                        SaveNamed(name);
                        EndWebStream(client);
                    }
                    client.PlayerName = null;
                }
                RemoveClient(client);
            }

            if (leave != null)
            {
                try
                {
                    await DeliverAsync(leave, CancellationToken.None);
                }
                catch (IOException)
                {
                }
            }
            if (detached)
            {
                try { await BroadcastStatesAsync(CancellationToken.None); }
                catch (IOException) { }
            }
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
                await DeliverFilteredMessageAsync(msg.Player, ColorMarkup.Wrap("bridge", "[VzGame] " + msg.Text), FilterBridgeMessage(msg, msg.Player), ct);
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
                await DeliverFilteredMessageAsync(player, ColorMarkup.Wrap("bridge", "[VzGame] " + msg.Text), FilterBridgeMessage(msg, player), ct);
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
                target = MessageRecipientsLocked().FirstOrDefault(c => string.Equals(c.PlayerName, player, StringComparison.OrdinalIgnoreCase));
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
            public WebSocketLink? Web { get; set; }
            public TcpClient? Tcp { get; set; }
            public IPAddress? Remote { get; set; }
            public WebStream? Stream { get; set; }
            public volatile bool Replaced;
            public bool CaptureOnly;
            public bool ReplayProtocol;
            public bool Staged;
            public bool TookOver;
            public bool ResumedStream;
            public bool Heartbeat;
            public string? ResumeSession;
            public long ResumeSeq = -1;
            public long ReplayFrom;
            public long LastReceived = Environment.TickCount64;
            public bool TokenRejected;
        }
    }
}
