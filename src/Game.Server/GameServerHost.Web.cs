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

                                await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = true, name = client.PlayerName, trusted = true }, _jsonOptions), ct);
                                continue;
                            }

                            if (op == "resume")
                            {
                                var token = root.TryGetProperty("token", out var tokEl) ? (tokEl.GetString() ?? "") : "";
                                if (!await LoginByTokenAsync(client, token, remote, ct))
                                {
                                    await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = false, clearToken = true, text = Loc.T("en", "login.wrongPassword") }, _jsonOptions), ct);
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

                            var issued = remember && client.PlayerName != null ? _store.IssueWebToken(client.PlayerName) : "";
                            await link.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = true, name = client.PlayerName, token = issued }, _jsonOptions), ct);
                            continue;
                        }

                        if (op == "state")
                        {
                            await SendStateAsync(client, ct);
                            continue;
                        }

                        if (op == "ping")
                        {
                            await link.SendAsync("{\"type\":\"pong\"}", ct);
                            continue;
                        }

                        var text = op == "cmd" && root.TryGetProperty("text", out var tEl)
                            ? (tEl.GetString() ?? "")
                            : raw;
                        var quit = await ExecuteAndDeliverAsync(client, text, ct);
                        if (quit)
                        {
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
            finally
            {
                await link.CloseAsync();
                await DisconnectAsync(client);
            }
        }

        private async Task<bool> LoginByTokenAsync(ConnectedClient client, string token, IPAddress? remote, CancellationToken ct)
        {
            if (_loginGuard.IsBlocked(remote, "_token", out var wait))
            {
                await SendToAsync(client, Loc.T("en", "login.locked"), ct);
                return false;
            }

            if (!_store.TryLoginByToken(token, out var character, out var message))
            {
                _loginGuard.Fail(remote, "_token");
                return false;
            }

            _loginGuard.Success(remote, "_token");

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
            if (client.Web != null)
            {
                await client.Web.SendAsync(JsonSerializer.Serialize(new { type = "auth", ok = true, name = character.Name, resumed = true }, _jsonOptions), ct);
            }
            await SendToAsync(client, message, ct);
            await DeliverAsync(join, ct);
            await DeliverBridgeAsync(character.Name, ct);
            await BroadcastStatesAsync(ct);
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
