using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    public static class BridgeSigner
    {
        public static string Sign(string secret, long unixSeconds, byte[] body)
        {
            var prefix = Encoding.UTF8.GetBytes(unixSeconds.ToString() + ".");
            var payload = new byte[prefix.Length + body.Length];
            Buffer.BlockCopy(prefix, 0, payload, 0, prefix.Length);
            Buffer.BlockCopy(body, 0, payload, prefix.Length, body.Length);
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(payload);
            var sb = new StringBuilder(hash.Length * 2);
            for (var i = 0; i < hash.Length; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }

            return "t=" + unixSeconds + ",v1=" + sb;
        }
    }

    public sealed class BridgeInboxMessage
    {
        public string ReplyTo { get; set; } = "";
        public string Player { get; set; } = "";
        public string Text { get; set; } = "";
        public string From { get; set; } = "";
    }

    /// <summary>File and webhook bridge between the MUD and VzGame.</summary>
    public sealed class BridgeService : IAssistantBridge, IDisposable
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly string _dir;
        private readonly string? _webhook;
        private readonly HttpClient _http;
        private readonly Action<string> _log;
        private readonly object _sync = new object();
        private readonly List<BridgeInboxMessage> _pending = new List<BridgeInboxMessage>();
        private long _offset;

        public BridgeService(string dir, string? webhook, Action<string> log, HttpClient? http = null)
        {
            _dir = dir;
            _webhook = string.IsNullOrWhiteSpace(webhook) ? null : webhook.Trim();
            _log = log;
            _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            Directory.CreateDirectory(_dir);
            LoadOffset();
            LoadPending();
        }

        public string Dir => _dir;

        public string Ask(AskRequest request)
        {
            var json = JsonSerializer.Serialize(request, JsonOptions);
            var body = Utf8.GetBytes(json);
            AppendLine(Path.Combine(_dir, "outbox.jsonl"), json);

            var secretPath = Path.Combine(_dir, "webhook.secret");
            if (!File.Exists(secretPath))
            {
                _log("Bridge webhook skipped: bridge/webhook.secret is missing.");
                return Loc.T("en", "error.bridgeMissing");
            }

            var secret = File.ReadAllText(secretPath, Utf8).Trim();
            if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(_webhook))
            {
                _log("Bridge webhook skipped: secret or webhook URL is missing.");
                return Loc.T("en", "error.bridgeMissing");
            }

            var player = request.Player;
            _ = Task.Run(() =>
            {
                var posted = PostWithRetry(body, secret);
                _log(posted ? "Bridge webhook delivered for " + player + "." : "Bridge webhook failed for " + player + ".");
            });
            return Loc.T("en", "ok.askSent");
        }

        public List<BridgeInboxMessage> PollInbox()
        {
            lock (_sync)
            {
                ReadNewLines();
                return new List<BridgeInboxMessage>();
            }
        }

        public List<BridgeInboxMessage> TakeDeliverable(Func<string, bool> isOnline)
        {
            lock (_sync)
            {
                ReadNewLines();
                var ready = new List<BridgeInboxMessage>();
                var keep = new List<BridgeInboxMessage>();
                foreach (var msg in _pending)
                {
                    if (isOnline(msg.Player))
                    {
                        ready.Add(msg);
                    }
                    else
                    {
                        keep.Add(msg);
                    }
                }

                _pending.Clear();
                _pending.AddRange(keep);
                SavePending();
                return ready;
            }
        }

        public List<BridgeInboxMessage> TakeForPlayer(string player)
        {
            lock (_sync)
            {
                ReadNewLines();
                var ready = _pending.Where(m => string.Equals(m.Player, player, StringComparison.OrdinalIgnoreCase)).ToList();
                _pending.RemoveAll(m => string.Equals(m.Player, player, StringComparison.OrdinalIgnoreCase));
                SavePending();
                return ready;
            }
        }

        public void Dispose()
        {
            _http.Dispose();
        }

        private bool PostWithRetry(byte[] body, string secret)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    using var req = new HttpRequestMessage(HttpMethod.Post, _webhook);
                    req.Content = new ByteArrayContent(body);
                    req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                    req.Headers.TryAddWithoutValidation("VzMud-Signature", BridgeSigner.Sign(secret, t, body));
                    using var resp = _http.Send(req);
                    if ((int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300)
                    {
                        return true;
                    }

                    _log("Bridge webhook HTTP " + (int)resp.StatusCode + ".");
                }
                catch (Exception ex)
                {
                    _log("Bridge webhook error: " + ex.GetType().Name);
                }
            }

            return false;
        }

        private void ReadNewLines()
        {
            var path = Path.Combine(_dir, "inbox.jsonl");
            if (!File.Exists(path))
            {
                return;
            }

            var bytes = File.ReadAllBytes(path);
            if (_offset > bytes.Length)
            {
                _offset = 0;
            }

            var lastNl = -1;
            for (var i = bytes.Length - 1; i >= _offset; i--)
            {
                if (bytes[i] == (byte)'\n')
                {
                    lastNl = i;
                    break;
                }
            }

            if (lastNl < _offset)
            {
                return;
            }

            var text = Utf8.GetString(bytes, (int)_offset, lastNl - (int)_offset + 1);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var msg = JsonSerializer.Deserialize<BridgeInboxMessage>(line, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (msg != null && !string.IsNullOrWhiteSpace(msg.Player) && !string.IsNullOrWhiteSpace(msg.Text))
                    {
                        _pending.Add(msg);
                    }
                }
                catch (JsonException)
                {
                    _log("Bridge inbox skipped a bad JSON line.");
                }
            }

            _offset = lastNl + 1;
            SaveOffset();
            SavePending();
        }

        private void AppendLine(string path, string json)
        {
            File.AppendAllText(path, json + "\n", Utf8);
        }

        private void LoadOffset()
        {
            var path = Path.Combine(_dir, "inbox.offset");
            if (File.Exists(path) && long.TryParse(File.ReadAllText(path, Utf8).Trim(), out var value) && value >= 0)
            {
                _offset = value;
            }
        }

        private void SaveOffset()
        {
            File.WriteAllText(Path.Combine(_dir, "inbox.offset"), _offset.ToString(), Utf8);
        }

        private void LoadPending()
        {
            var path = Path.Combine(_dir, "pending.jsonl");
            if (!File.Exists(path))
            {
                return;
            }

            foreach (var line in File.ReadAllLines(path, Utf8))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var msg = JsonSerializer.Deserialize<BridgeInboxMessage>(line, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (msg != null)
                    {
                        _pending.Add(msg);
                    }
                }
                catch (JsonException)
                {
                }
            }
        }

        private void SavePending()
        {
            var path = Path.Combine(_dir, "pending.jsonl");
            var lines = _pending.Select(m => JsonSerializer.Serialize(m, JsonOptions));
            File.WriteAllText(path, string.Join("\n", lines) + (_pending.Count > 0 ? "\n" : ""), Utf8);
        }
    }
}
