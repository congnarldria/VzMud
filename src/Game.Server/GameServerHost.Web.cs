using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Game.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Game.Server
{
    public sealed partial class GameServerHost
    {

        public sealed class ChatRecord
        {
            public string Channel { get; set; } = "global"; // room, global, party, tell, vzgame
            public string Sender { get; set; } = "";
            public string Target { get; set; } = "";
            public string Text { get; set; } = "";
            public string Time { get; set; } = "";
        }

        private readonly object _chatSync = new object();
        private readonly Dictionary<string, List<ChatRecord>> _chatHistory = new Dictionary<string, List<ChatRecord>>(StringComparer.OrdinalIgnoreCase);
        private const int MaxChatPerChannel = 50;

        private void RecordAndBroadcastChat(string channel, string sender, string target, string text, IEnumerable<ConnectedClient> recipients)
        {
            var rec = new ChatRecord
            {
                Channel = channel,
                Sender = sender,
                Target = target,
                Text = ColorMarkup.Strip(text ?? ""),
                Time = DateTime.Now.ToString("HH:mm:ss")
            };

            lock (_chatSync)
            {
                if (!_chatHistory.TryGetValue(channel, out var list))
                {
                    list = new List<ChatRecord>();
                    _chatHistory[channel] = list;
                }
                list.Add(rec);
                if (list.Count > MaxChatPerChannel)
                {
                    list.RemoveRange(0, list.Count - MaxChatPerChannel);
                }
            }

            var payload = JsonSerializer.Serialize(new { type = "chat", message = rec }, _jsonOptions);
            foreach (var c in recipients)
            {
                if (c.Web != null && !FilterChatRecord(IgnoreRecipient(c), rec))
                {
                    _ = c.Web.SendAsync(payload, CancellationToken.None);
                }
            }
        }

        private async Task SendChatHistoryAsync(ConnectedClient client, CancellationToken ct)
        {
            if (client.Web == null || client.PlayerName == null) return;
            var all = new List<ChatRecord>();
            lock (_chatSync)
            {
                foreach (var kv in _chatHistory)
                {
                    foreach (var rec in kv.Value)
                    {
                        if (kv.Key == "tell" &&
                            !string.Equals(rec.Sender, client.PlayerName, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(rec.Target, client.PlayerName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (kv.Key == "vzgame" &&
                            !string.Equals(rec.Sender, client.PlayerName, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(rec.Target, client.PlayerName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (!FilterChatRecord(client.PlayerName, rec)) all.Add(rec);
                    }
                }
            }

            var payload = JsonSerializer.Serialize(new { type = "chatHistory", messages = all }, _jsonOptions);
            await client.Web.SendAsync(payload, ct);
        }

        private void EmitStructuredChatForCommand(ConnectedClient senderClient, string rawLine, CommandResult result)
        {
            if (!result.Ok || senderClient.PlayerName == null || string.IsNullOrWhiteSpace(rawLine)) return;
            var trimmed = rawLine.Trim();
            string verb, rest;
            var sp = trimmed.IndexOf(' ');
            if (trimmed.StartsWith("'")) { verb = "say"; rest = trimmed.Substring(1).Trim(); }
            else if (sp < 0) { verb = trimmed.ToLowerInvariant(); rest = ""; }
            else { verb = trimmed.Substring(0, sp).ToLowerInvariant(); rest = trimmed.Substring(sp + 1).Trim(); }

            if (string.IsNullOrEmpty(rest)) return;

            List<ConnectedClient> onlineWeb;
            lock (_clientSync)
            {
                onlineWeb = _clients.Where(c => c.Web != null && c.PlayerName != null).ToList();
            }

            if (verb == "say")
            {
                var actor = _world.GetPlayer(senderClient.PlayerName);
                var targets = onlineWeb.Where(c => { var p = _world.GetPlayer(c.PlayerName!); return actor != null && p != null && SamePlace(actor, p); }).ToList();
                RecordAndBroadcastChat("room", senderClient.PlayerName, "", rest, targets);
            }
            else if (verb == "chat")
            {
                RecordAndBroadcastChat("global", senderClient.PlayerName, "", rest, onlineWeb);
            }
            else if (verb == "ptell" || verb == "gtell" || verb == "p")
            {
                var actor = _world.GetPlayer(senderClient.PlayerName);
                var targets = onlineWeb.Where(c => { var p = _world.GetPlayer(c.PlayerName!); return actor != null && p != null && (c.PlayerName == senderClient.PlayerName || (actor.PartyId != null && actor.PartyId == p.PartyId)); }).ToList();
                RecordAndBroadcastChat("party", senderClient.PlayerName, "", rest, targets);
            }
            else if (verb == "tell" || verb == "reply")
            {
                var targetName = "";
                var body = rest;
                if (verb == "tell")
                {
                    var s2 = rest.IndexOf(' ');
                    if (s2 > 0) { targetName = rest.Substring(0, s2).Trim(); body = rest.Substring(s2 + 1).Trim(); }
                }
                else
                {
                    targetName = _world.GetPlayer(senderClient.PlayerName)?.LastTellFrom ?? "";
                }
                var targets = onlineWeb.Where(c =>
                    string.Equals(c.PlayerName, senderClient.PlayerName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.PlayerName, targetName, StringComparison.OrdinalIgnoreCase)).ToList();
                RecordAndBroadcastChat("tell", senderClient.PlayerName, targetName, body, targets);
            }
            else if (verb == "ask")
            {
                var targets = onlineWeb.Where(c => string.Equals(c.PlayerName, senderClient.PlayerName, StringComparison.OrdinalIgnoreCase)).ToList();
                RecordAndBroadcastChat("vzgame", senderClient.PlayerName, "VzGame", rest, targets);
            }
        }

        private async Task StartWebAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();

            var bindIp = BindAddress.Parse(_launch?.WebBind);
            var certPath = _launch?.WebCertPath ?? "";
            var certPass = _launch?.WebCertPassword ?? "";
            if (string.IsNullOrEmpty(certPass))
            {
                certPass = Environment.GetEnvironmentVariable("VZMUD_WEB_CERT_PASSWORD") ?? "";
            }

            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                kestrel.Limits.MaxRequestBodySize = _maxMessageBytes;
                kestrel.Listen(bindIp, _webPort, listen =>
                {
                    if (!string.IsNullOrWhiteSpace(certPath))
                    {
                        var cert = new X509Certificate2(certPath, certPass);
                        listen.UseHttps(cert);
                    }
                });
            });

            var app = builder.Build();
            app.UseWebSockets(new WebSocketOptions
            {
                KeepAliveInterval = TimeSpan.FromSeconds(30)
            });

            app.MapGet("/", async ctx =>
            {
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                await ctx.Response.WriteAsync(WebClientPage.Html);
            });

            app.MapGet("/health", () => Results.Ok(new { ok = true, online = OnlineCount }));

            app.MapGet("/docs/protocol", async ctx =>
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                var docPath = Path.Combine(AppContext.BaseDirectory, "docs", "PROTOCOL.md");
                if (!File.Exists(docPath)) docPath = Path.Combine(Directory.GetCurrentDirectory(), "docs", "PROTOCOL.md");
                var text = File.Exists(docPath) ? await File.ReadAllTextAsync(docPath) : Loc.T("en", "help.script");
                await ctx.Response.WriteAsync(text);
            });

            app.Map("/ws", async ctx =>
            {
                if (!ctx.WebSockets.IsWebSocketRequest)
                {
                    ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await ctx.Response.WriteAsync("WebSocket required.");
                    return;
                }

                var remote = ctx.Connection.RemoteIpAddress;
                if (!_connections.TryEnter(remote))
                {
                    ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await ctx.Response.WriteAsync("Too many connections.");
                    return;
                }

                try
                {
                    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
                    await HandleWebSocketAsync(socket, remote, _cts.Token);
                }
                finally
                {
                    _connections.Leave(remote);
                }
            });

            await app.StartAsync(_cts.Token);
            _webApp = app;

            var server = app.Services.GetRequiredService<IServer>();
            var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
            if (addresses != null)
            {
                foreach (var addr in addresses)
                {
                    if (Uri.TryCreate(addr, UriKind.Absolute, out var uri) && uri.Port > 0)
                    {
                        _webBoundPort = uri.Port;
                        break;
                    }
                }
            }

            if (_webBoundPort == 0)
            {
                _webBoundPort = _webPort;
            }
        }

        private async Task HandleWebSocketAsync(WebSocket socket, IPAddress? remote, CancellationToken ct)
        {
            var link = new WebSocketLink(socket, _maxMessageBytes);
            var client = new ConnectedClient { Web = link, Remote = remote };
            AddClient(client);
            try
            {
                var trustedForIp = LocalLogin.FindTrustedNameForAddress(remote, _trustedAddresses);
                await link.SendAsync(JsonSerializer.Serialize(new
                {
                    type = "hello",
                    protocol = 1,
                    minPasswordLength = _store.MinPasswordLength,
                    trustedName = trustedForIp ?? ""
                }, _jsonOptions), ct);

                while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    string? raw;
                    try
                    {
                        raw = await ReadIdleAsync(() => link.ReceiveAsync(ct), ct);
                    }
                    catch (InvalidOperationException)
                    {
                        await link.SendAsync(JsonSerializer.Serialize(new { type = "error", text = "message too large" }, _jsonOptions), ct);
                        break;
                    }

                    if (raw == null)
                    {
                        break;
                    }

                    JsonDocument doc;
                    try
                    {
                        doc = JsonDocument.Parse(raw);
                    }
                    catch (JsonException)
                    {
                        await link.SendAsync(JsonSerializer.Serialize(new { type = "error", text = Loc.T("en", "json.bad") }, _jsonOptions), ct);
                        continue;
                    }

                    using (doc)
                    {
                        var root = doc.RootElement;
                        var op = root.TryGetProperty("op", out var opEl) ? (opEl.GetString() ?? "") : "";

                        Interlocked.Exchange(ref client.LastReceived, Environment.TickCount64);

                        if (client.Replaced)
                        {
                            break;
                        }

                        if (op == "ping")
                        {
                            if (root.TryGetProperty("heartbeat", out var hb) && hb.ValueKind == JsonValueKind.True)
                                client.Heartbeat = true;
                            await link.SendAsync("{\"type\":\"pong\"}", ct);
                            continue;
                        }

                        if (client.PlayerName == null && (op == "login" || op == "resume" || op == "trusted"))
                        {
                            ReadWebResumeCursor(client, root);
                            if (client.ReplayProtocol) client.Heartbeat = true;
                        }

                        if (client.PlayerName == null)
                        {
                            if (op == "trusted")
                            {
                                var trustedName = LocalLogin.FindTrustedNameForAddress(remote, _trustedAddresses);
                                if (string.IsNullOrEmpty(trustedName) || !LocalLogin.IsTrustedAddress(remote, trustedName, _trustedAddresses))
                                {
                                    await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = false, text = Loc.T("en", "json.loginFailed") }, _jsonOptions), ct);
                                    continue;
                                }

                                Console.WriteLine("Trusted device login (web): " + trustedName + " from " + (remote?.ToString() ?? "unknown") + ".");
                                var okTrusted = await LoginAsync(client, trustedName, "", true, remote, ct);
                                if (!okTrusted)
                                {
                                    await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = false, text = Loc.T("en", "json.loginFailed") }, _jsonOptions), ct);
                                    continue;
                                }

                                await FinishWebResumeAsync(client, new Dictionary<string, object?> { ["type"] = "auth", ["ok"] = true, ["name"] = client.PlayerName, ["trusted"] = true }, ct);
                                continue;
                            }

                            if (op == "resume")
                            {
                                var token = root.TryGetProperty("token", out var tokEl) ? (tokEl.GetString() ?? "") : "";
                                if (!await LoginByTokenAsync(client, token, remote, ct))
                                {
                                    var resumeError = client.TokenRejected
                                        ? "Your saved session has expired. Please log in again. / 儲存的登入已失效，請重新登入。"
                                        : "Could not resume the session yet. / 暫時無法恢復連線。";
                                    await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = false, clearToken = client.TokenRejected, retryable = !client.TokenRejected, text = resumeError }, _jsonOptions), ct);
                                }
                                continue;
                            }

                            if (op != "login")
                            {
                                await link.SendAsync(JsonSerializer.Serialize(new { type = "error", text = Loc.T("en", "json.needLogin") }, _jsonOptions), ct);
                                continue;
                            }

                            var name = root.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                            var password = root.TryGetProperty("password", out var pEl) ? (pEl.GetString() ?? "") : "";
                            var remember = root.TryGetProperty("remember", out var rEl) && rEl.ValueKind == JsonValueKind.True;

                            // Web sessions NEVER skip password, even from loopback.
                            var ok = await LoginAsync(client, name, password, false, remote, ct);
                            if (!ok)
                            {
                                await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = false, text = Loc.T("en", "json.loginFailed") }, _jsonOptions), ct);
                                continue;
                            }

                            if (client.PlayerName != null && root.TryGetProperty("timezone", out var tzEl) && tzEl.ValueKind == JsonValueKind.String)
                            {
                                var tzVal = (tzEl.GetString() ?? "").Trim();
                                if (!string.IsNullOrEmpty(tzVal))
                                {
                                    lock (_worldSync)
                                    {
                                        if (client.PlayerName != null && !client.Replaced)
                                            _world.ExecuteText(client.PlayerName, "timezone " + tzVal);
                                    }
                                }
                            }
                            var issued = remember && client.PlayerName != null ? _store.IssueWebToken(client.PlayerName) : "";
                            var auth = new Dictionary<string, object?> { ["type"] = "auth", ["ok"] = true, ["name"] = client.PlayerName, ["token"] = issued };
                            if (!remember && client.ReplayProtocol && client.PlayerName != null)
                                auth["reconnectToken"] = IssueEphemeralWebToken(client.PlayerName);
                            await FinishWebResumeAsync(client, auth, ct);
                            continue;
                        }

                        if (op == "state")
                        {
                            await SendStateAsync(client, ct);
                            continue;
                        }
                        if (op == "entity")
                        {
                            if (client.PlayerName != null)
                                await ExecuteWebEntityAsync(client, root, ct);
                            continue;
                        }

                        var text = op == "cmd" && root.TryGetProperty("text", out var tEl)
                            ? (tEl.GetString() ?? "")
                            : raw;
                        if (op == "cmd" && client.PlayerName != null &&
                            CommandParser.Parse(text).Type == ActionType.SetLang)
                        {
                            var explicitTap = root.TryGetProperty("languageTap", out var tapEl) && tapEl.ValueKind == JsonValueKind.True;
                            if (!explicitTap)
                            {
                                // Reconnects and legacy clients must silently adopt the saved preference.
                                await SendStateAsync(client, ct);
                                continue;
                            }
                        }
                        var quit = await ExecuteAndDeliverAsync(client, text, ct);
                        if (quit)
                        {
                            if (!client.Replaced && client.PlayerName == null)
                            {
                                await link.SendAsync("{\"type\":\"loggedOut\"}", ct);
                            }
                            break;
                        }
                    }
                }
            }
            catch (WebSocketException)
            {
            }
            catch (IOException)
            {
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                await DisconnectAsync(client);
                if (!client.Replaced)
                {
                    await link.CloseAsync();
                }
            }
        }

        private async Task<bool> LoginByTokenAsync(ConnectedClient client, string token, IPAddress? remote, CancellationToken ct)
        {
            client.TokenRejected = false;
            if (_loginGuard.IsBlocked(remote, "_token", out var wait))
            {
                await SendToAsync(client, Loc.T("en", "login.locked"), ct);
                return false;
            }

            Character character = new Character();
            string message = "";
            var authenticated = client.Web != null && TryEphemeralWebLogin(token, out character, out message);
            if (!authenticated)
            {
                authenticated = _store.TryLoginByToken(token, out character, out message);
            }
            if (!authenticated)
            {
                client.TokenRejected = true;
                _loginGuard.Fail(remote, "_token");
                return false;
            }

            _loginGuard.Success(remote, "_token");

            CommandResult join = await AttachCharacterAsync(client, character);
            if (!join.Ok)
            {
                await DeliverAsync(join, ct);
                return false;
            }

            if (client.Web != null && !client.ReplayProtocol)
            {
                await CompleteWebAuthAsync(client, new Dictionary<string, object?> { ["type"] = "auth", ["ok"] = true, ["name"] = character.Name, ["resumed"] = true }, ct);
            }
            if (!(client.Staged && client.ResumedStream))
            {
                await SendToAsync(client, message, ct);
            }
            await DeliverAsync(join, ct);
            if (client.Web != null && client.ReplayProtocol)
            {
                await CompleteWebAuthAsync(client, new Dictionary<string, object?> { ["type"] = "auth", ["ok"] = true, ["name"] = character.Name, ["resumed"] = true }, ct);
            }
            if (client.Replaced) return true;
            await DeliverBridgeAsync(character.Name, ct);
            await BroadcastStatesAsync(ct);
            await SendChatHistoryAsync(client, ct);
            return true;
        }

        private async Task<string?> ReadIdleAsync(Func<Task<string?>> readOp, CancellationToken ct)
        {
            var timeout = TimeSpan.FromSeconds(Math.Max(5, _idleTimeoutSec));
            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var readTask = readOp();
            var delayTask = Task.Delay(timeout, delayCts.Token);
            var finished = await Task.WhenAny(readTask, delayTask);
            if (finished == readTask)
            {
                delayCts.Cancel();
                return await readTask;
            }

            return null;
        }

        private bool TryHandlePassword(ConnectedClient client, string line, out CommandResult result)
        {
            result = new CommandResult { Ok = true };
            if (client.PlayerName == null || string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            var trimmed = line.Trim();
            var parts = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return false;
            }

            var verb = parts[0].ToLowerInvariant();
            var player = _world.GetPlayer(client.PlayerName);
            var lang = player?.Character.Lang ?? "en";

            if (verb == "password" || verb == "passwd")
            {
                if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]))
                {
                    result.Ok = false;
                    result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = Loc.F(lang, "err.passwordUsage", _store.MinPasswordLength) });
                    return true;
                }

                var newPass = parts[1].Trim();
                if (!_store.SetPassword(client.PlayerName, newPass, out var msg))
                {
                    result.Ok = false;
                    result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = msg });
                    return true;
                }

                result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = msg });
                return true;
            }

            if (verb == "api")
            {
                var sub = parts.Length >= 2 ? parts[1].Trim().ToLowerInvariant() : "";
                if (sub == "token")
                {
                    var tok = _store.IssueWebToken(client.PlayerName);
                    result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = Loc.F(lang, "ok.apiToken", JsonPort, tok) });
                    return true;
                }
                if (sub == "revoke")
                {
                    _store.RevokeWebTokens(client.PlayerName);
                    result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = Loc.T(lang, "ok.apiRevoked") });
                    return true;
                }
                result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = Loc.F(lang, "ok.apiInfo", JsonPort) });
                return true;
            }

            if (verb == "logout" && parts.Length >= 2 && parts[1].Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                _store.RevokeWebTokens(client.PlayerName);
                RevokeEphemeralWebTokens(client.PlayerName);
                DisconnectOtherSessions(client);
                result.Messages.Add(new GameMessage { Scope = MessageScope.Self, ActorName = client.PlayerName, Text = Loc.T(lang, "ok.logoutAll") });
                return true;
            }

            return false;
        }

        private void DisconnectOtherSessions(ConnectedClient current)
        {
            List<ConnectedClient> others;
            lock (_clientSync)
            {
                others = _clients.Where(c =>
                    !ReferenceEquals(c, current) &&
                    string.Equals(c.PlayerName, current.PlayerName, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            foreach (var other in others)
            {
                try { other.Tcp?.Close(); } catch { }
                if (other.Web != null)
                {
                    _ = other.Web.CloseAsync();
                }
            }
        }
    }
}
