using System.Security.Cryptography;
using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    public sealed partial class GameServerHost
    {
        private const int WebReplayLimit = 300;
        private const int WebReplayMaxBytes = 256 * 1024;
        private const long WebQuietResumeMs = 15000;
        private const long WebHeartbeatTimeoutMs = 45000;

        private sealed class WebOutput
        {
            public long Seq;
            public string Payload = "";
        }

        private sealed class WebStream
        {
            public string Id = Guid.NewGuid().ToString("N");
            public string Name = "";
            public long Seq;
            public int Bytes;
            public Queue<WebOutput> Messages = new Queue<WebOutput>();
            public ConnectedClient? Active;
            public ConnectedClient Placeholder = new ConnectedClient();
            public bool Detached;
            public bool Announced;
            public long DetachedAt;
            public bool Removed;
        }

        private sealed class EphemeralWebToken
        {
            public string Name = "";
            public string Credential = "";
        }

        private readonly Dictionary<string, WebStream> _webStreams = new Dictionary<string, WebStream>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, EphemeralWebToken> _ephemeralWebTokens = new Dictionary<string, EphemeralWebToken>(StringComparer.Ordinal);
        private int WebLinkDeadSeconds => _launch != null && _launch.WebLinkDeadSeconds > 0 ? _launch.WebLinkDeadSeconds : 600;

        private static void ReadWebResumeCursor(ConnectedClient client, JsonElement root)
        {
            client.ReplayProtocol = root.TryGetProperty("replay", out var replay) && replay.ValueKind == JsonValueKind.True;
            client.ResumeSession = root.TryGetProperty("session", out var session) && session.ValueKind == JsonValueKind.String ? session.GetString() : null;
            client.ResumeSeq = root.TryGetProperty("lastSeq", out var seq) && seq.ValueKind == JsonValueKind.Number && seq.TryGetInt64(out var n) ? n : -1;
        }

        private string IssueEphemeralWebToken(string name)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var credential = _store.GetCredentialFingerprint(name);
            lock (_clientSync)
            {
                // At most one temporary reconnect token is needed for the current page session.
                foreach (var key in _ephemeralWebTokens.Where(kv => string.Equals(kv.Value.Name, name, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
                    _ephemeralWebTokens.Remove(key);
                _ephemeralWebTokens[token] = new EphemeralWebToken { Name = name, Credential = credential };
            }
            return token;
        }

        private void RevokeEphemeralWebTokens(string name)
        {
            lock (_clientSync)
            {
                foreach (var key in _ephemeralWebTokens.Where(kv => string.Equals(kv.Value.Name, name, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
                    _ephemeralWebTokens.Remove(key);
            }
        }

        private bool TryEphemeralWebLogin(string token, out Character character, out string message)
        {
            character = new Character();
            message = "";
            EphemeralWebToken? entry;
            lock (_clientSync) _ephemeralWebTokens.TryGetValue(token ?? "", out entry);
            if (entry == null) return false;
            if (!_store.TryTrustedLocalLogin(entry.Name, out character, out message)) return false;
            return string.Equals(entry.Credential, _store.GetCredentialFingerprint(entry.Name), StringComparison.Ordinal);
        }

        /// <summary>
        /// Attach an authenticated connection. A web takeover preserves the live world entity,
        /// including its position, party, battle, companions, and effects.
        /// </summary>
        private async Task<CommandResult> AttachCharacterAsync(ConnectedClient client, Character character)
        {
            var retired = new List<ConnectedClient>();
            CommandResult join;
            CommandResult? notices = null;
            client.TookOver = false;

            lock (_worldSync)
            {
                var name = character.Name;
                var player = _world.GetPlayer(name);
                WebStream? stream;
                List<ConnectedClient> others;
                lock (_clientSync)
                {
                    _webStreams.TryGetValue(name, out stream);
                    others = _clients.Where(c => !ReferenceEquals(c, client) &&
                        string.Equals(c.PlayerName, name, StringComparison.OrdinalIgnoreCase)).ToList();
                }

                // Do not restore a session whose grace period has already elapsed.
                if (stream != null && stream.Detached &&
                    (player == null || !player.Online ||
                     (player.IsLinkDead && _state.Clock.NowMs - stream.DetachedAt >= WebLinkDeadSeconds * 1000L)))
                {
                    if (player != null && player.Online)
                    {
                        SaveNamed(name);
                        notices = _world.Leave(name);
                    }
                    RemoveWebStream(stream);
                    stream = null;
                    // Reload the saved character so the latest position and progress are used.
                    if (player != null) character = _world.ExportCharacter(name) ?? character;
                }

                var takeover = client.Web != null || stream != null || others.Any(c => c.Web != null);
                if (player != null && player.Online)
                {
                    lock (_state.Sync)
                    {
                        if (takeover)
                        {
                            client.TookOver = true;
                            player.IsLinkDead = true;
                        }
                    }
                }

                join = _world.Join(character);
                if (join.Ok)
                {
                    player = _world.GetPlayer(name);
                    if (player != null)
                    {
                        lock (_state.Sync) player.LinkDeadGraceSeconds = 0;
                    }

                    lock (_clientSync)
                    {
                        foreach (var other in others)
                        {
                            if (!takeover) continue;
                            other.Replaced = true;
                            other.PlayerName = null;
                            _clients.Remove(other);
                            retired.Add(other);
                        }

                        client.PlayerName = name;
                        if (stream == null && client.Web != null)
                        {
                            stream = new WebStream { Name = name };
                            stream.Placeholder = new ConnectedClient { PlayerName = name, Stream = stream, CaptureOnly = true };
                            _webStreams[name] = stream;
                        }

                        if (stream != null)
                        {
                            if (stream.Detached && stream.Announced)
                            {
                                var zh = player != null && Loc.IsChinese(player.Character.Lang);
                                notices ??= new CommandResult();
                                notices.Add(name, zh ? $"{name} 重新連線了。" : $"{name} reconnected.", MessageScope.OthersOnTile);
                            }
                            stream.Detached = false;
                            stream.Announced = false;
                            stream.Active = client;
                            if (client.Web != null)
                            {
                                client.Stream = stream;
                                client.Staged = client.ReplayProtocol;
                                var same = string.Equals(client.ResumeSession, stream.Id, StringComparison.Ordinal);
                                client.ResumedStream = same && client.ResumeSeq >= 0 && client.ResumeSeq <= stream.Seq;
                                client.ReplayFrom = client.ResumedStream ? client.ResumeSeq : stream.Seq;
                            }
                        }
                    }

                    if (client.Staged && client.ResumedStream)
                    {
                        // The returning page still shows its previous log. Replay missed output only.
                        join.Messages.RemoveAll(m => m.Scope == MessageScope.Self);
                    }
                    else if (client.Staged && client.TookOver)
                    {
                        // Keep the join description for a fresh page.
                    }
                }
            }

            foreach (var old in retired)
            {
                try { old.Tcp?.Close(); } catch { }
                if (old.Web != null)
                {
                    old.Web.Retire(JsonSerializer.Serialize(new
                    {
                        type = "replaced",
                        text = "This character connected from another window or device. / 此角色已在另一個視窗或裝置連線。"
                    }, _jsonOptions));
                }
            }

            if (notices != null && notices.Messages.Count > 0)
            {
                await DeliverAsync(notices, CancellationToken.None);
            }
            return join;
        }

        // Caller holds _worldSync.
        private void RemoveWebStream(WebStream stream)
        {
            lock (_clientSync)
            {
                stream.Removed = true;
                if (_webStreams.TryGetValue(stream.Name, out var current) && ReferenceEquals(current, stream))
                    _webStreams.Remove(stream.Name);
            }
        }

        private void EndWebStream(ConnectedClient client)
        {
            lock (_clientSync)
            {
                var stream = client.Stream;
                if (stream == null && client.PlayerName != null)
                    _webStreams.TryGetValue(client.PlayerName, out stream);
                if (stream != null && ReferenceEquals(stream.Active, client))
                {
                    stream.Removed = true;
                    _webStreams.Remove(stream.Name);
                }
            }
        }

        private void RecordWebText(WebStream stream, string colored, string? markup = null)
        {
            if (stream == null) return;
            lock (_clientSync)
            {
                var active = stream.Active;
                if (stream.Removed)
                {
                    return;
                }
                stream.Seq++;
                var payload = markup != null && markup != colored
                    ? JsonSerializer.Serialize(new { type = "text", text = colored, markup, session = stream.Id, seq = stream.Seq }, _jsonOptions)
                    : JsonSerializer.Serialize(new { type = "text", text = colored, session = stream.Id, seq = stream.Seq }, _jsonOptions);
                stream.Messages.Enqueue(new WebOutput { Seq = stream.Seq, Payload = payload });
                stream.Bytes += payload.Length * 2;
                while (stream.Messages.Count > WebReplayLimit || (stream.Messages.Count > 1 && stream.Bytes > WebReplayMaxBytes))
                {
                    stream.Bytes -= stream.Messages.Dequeue().Payload.Length * 2;
                }
                if (active?.Web != null && !active.Staged && !active.Replaced)
                {
                    active.Web.Queue(payload);
                }
            }
        }

        private Task CompleteWebAuthAsync(ConnectedClient client, Dictionary<string, object?> auth, CancellationToken ct)
        {
            if (client.Web == null) return Task.CompletedTask;
            if (client.PlayerName != null)
            {
                var savedPlayer = _world.GetPlayer(client.PlayerName);
                if (savedPlayer != null) auth["lang"] = Loc.Normalize(savedPlayer.Character.Lang);
            }
            Task sent;
            lock (_clientSync)
            {
                var stream = client.Stream;
                if (client.Replaced || stream == null || stream.Removed)
                {
                    return Task.CompletedTask;
                }
                if (client.ReplayProtocol)
                {
                    auth["session"] = stream.Id;
                    auth["seq"] = stream.Seq;
                    auth["restored"] = client.ResumedStream;
                }
                sent = client.Web.SendAsync(JsonSerializer.Serialize(auth, _jsonOptions), CancellationToken.None);

                if (client.Staged)
                {
                    var first = stream.Messages.Count > 0 ? stream.Messages.Peek().Seq : stream.Seq + 1;
                    if (client.ResumedStream && client.ReplayFrom + 1 < first)
                    {
                        var player = _world.GetPlayer(stream.Name);
                        var zh = player != null && Loc.IsChinese(player.Character.Lang);
                        client.Web.Queue(JsonSerializer.Serialize(new
                        {
                            type = "text",
                            text = zh ? "[部分較早的訊息已無法補回。]" : "[Some older messages are no longer available.]"
                        }, _jsonOptions));
                    }
                    foreach (var output in stream.Messages)
                    {
                        if (output.Seq > client.ReplayFrom) client.Web.Queue(output.Payload);
                    }
                    client.Staged = false;
                }
            }
            return sent.WaitAsync(ct);
        }

        private async Task FinishWebResumeAsync(ConnectedClient client, Dictionary<string, object?> auth, CancellationToken ct)
        {
            await CompleteWebAuthAsync(client, auth, ct);
            if (client.ReplayProtocol)
            {
                await SendChatHistoryAsync(client, ct);
                await SendStateAsync(client, ct);
            }
        }

        private List<ConnectedClient> MessageRecipientsLocked()
        {
            var recipients = _clients.Where(c => c.PlayerName != null).ToList();
            foreach (var stream in _webStreams.Values)
            {
                if (stream.Detached && !stream.Removed) recipients.Add(stream.Placeholder);
            }
            return recipients;
        }

        private async Task MaintainWebSessionsAsync(CancellationToken ct)
        {
            var now = _state.Clock.NowMs;
            var notices = new CommandResult();
            var stale = new List<ConnectedClient>();

            lock (_worldSync)
            {
                lock (_clientSync)
                {
                    var wall = Environment.TickCount64;
                    foreach (var c in _clients)
                    {
                        if (c.Web != null && c.PlayerName != null && c.Heartbeat &&
                            wall - Interlocked.Read(ref c.LastReceived) > WebHeartbeatTimeoutMs)
                        {
                            stale.Add(c);
                        }
                    }
                }

                WebStream[] streams;
                lock (_clientSync) streams = _webStreams.Values.ToArray();
                foreach (var stream in streams)
                {
                    if (!stream.Detached) continue;
                    var player = _world.GetPlayer(stream.Name);
                    if (player == null || !player.Online)
                    {
                        if (player != null) SaveNamed(stream.Name);
                        RevokeEphemeralWebTokens(stream.Name);
                        RemoveWebStream(stream);
                        continue;
                    }
                    if (!stream.Announced && now - stream.DetachedAt >= WebQuietResumeMs)
                    {
                        stream.Announced = true;
                        var zh = Loc.IsChinese(player.Character.Lang);
                        notices.Add(stream.Name, zh ? $"{stream.Name} 斷線了。" : $"{stream.Name} lost connection.", MessageScope.OthersOnTile);
                    }
                }
            }

            foreach (var c in stale) c.Web?.Abort();
            if (notices.Messages.Count > 0) await DeliverAsync(notices, ct);
        }
    }
}
