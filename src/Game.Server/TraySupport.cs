using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Game.Server
{
    /// <summary>Launch settings shared by the console server and the Windows tray host.</summary>
    public sealed class ServerLaunchOptions
    {
        public int TelnetPort { get; set; } = 4000;
        public int JsonPort { get; set; } = 4001;
        /// <summary>HTTP phone client port. 0 disables the web listener. FromArgs defaults this to 8080.</summary>
        public int WebPort { get; set; }
        public string TelnetBind { get; set; } = "0.0.0.0";
        public string JsonBind { get; set; } = "0.0.0.0";
        public string WebBind { get; set; } = "0.0.0.0";
        /// <summary>When true, raw telnet from loopback may skip the password for localTrusted names. Web and JSON never skip.</summary>
        public bool TrustLoopback { get; set; } = true;
        public int MinPasswordLength { get; set; } = 8;
        public int MaxConnectionsPerIp { get; set; } = 8;
        public int IdleTimeoutSec { get; set; } = 900;
        public int MaxMessageBytes { get; set; } = 65536;
        public int LoginMaxFailures { get; set; } = 5;
        public int LoginLockSeconds { get; set; } = 30;
        public int WebTokenDays { get; set; } = 30;
        /// <summary>Seconds a disconnected web character remains in the world. Configurable as webLinkDeadSeconds in server.json.</summary>
        public int WebLinkDeadSeconds { get; set; } = 600;
        public string WebCertPath { get; set; } = "";
        public string WebCertPassword { get; set; } = "";
        public string DataDir { get; set; } = DefaultDataDir();
        public int CombatIntervalMs { get; set; } = Game.Core.GameConstants.DefaultCombatIntervalMs;
        public bool Aggro { get; set; }
        public string LogPath { get; set; } = DefaultLogPath();
        public string ContentDir { get; set; } = "";
        public string PrivateContentDir { get; set; } = "content-private";
        public string BridgeDir { get; set; } = "";
        public string BotWebhook { get; set; } = DefaultBotWebhook;
        public List<string> Admins { get; set; } = new List<string>();
        public List<string> BotPlayers { get; set; } = new List<string>();
        public List<string> LocalTrusted { get; set; } = new List<string>();
        public Dictionary<string, List<string>> TrustedAddresses { get; set; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public bool EnableLiveServices { get; set; }

        public const string DefaultBotWebhook = "https://api2.cursor.sh/automations/webhook/c6b522ce-421d-5cfd-a100-d7141cfaf896";

        public static string DefaultDataDir()
        {
            return Path.Combine(AppContext.BaseDirectory, "data", "players");
        }

        public static string DefaultLogPath()
        {
            return Path.Combine(AppContext.BaseDirectory, "logs", "server.log");
        }

        public static ServerLaunchOptions FromArgs(string[] args)
        {
            var options = new ServerLaunchOptions();
            var envCombat = Environment.GetEnvironmentVariable("VZMUD_COMBAT_MS");
            if (!string.IsNullOrWhiteSpace(envCombat) && int.TryParse(envCombat, out var parsedCombat) && parsedCombat > 0)
            {
                options.CombatIntervalMs = parsedCombat;
            }

            options.Aggro = IsTruthy(Environment.GetEnvironmentVariable("VZMUD_AGGRO"));
            options.EnableLiveServices = true;
            options.WebPort = 8080;
            ApplyConfigFile(options);
            ApplyEnv(options);

            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == "--telnet-port" && i + 1 < args.Length) options.TelnetPort = int.Parse(args[++i]);
                else if (args[i] == "--json-port" && i + 1 < args.Length) options.JsonPort = int.Parse(args[++i]);
                else if (args[i] == "--web-port" && i + 1 < args.Length) options.WebPort = int.Parse(args[++i]);
                else if (args[i] == "--telnet-bind" && i + 1 < args.Length) options.TelnetBind = args[++i];
                else if (args[i] == "--json-bind" && i + 1 < args.Length) options.JsonBind = args[++i];
                else if (args[i] == "--web-bind" && i + 1 < args.Length) options.WebBind = args[++i];
                else if (args[i] == "--trust-loopback" && i + 1 < args.Length) options.TrustLoopback = IsTruthy(args[++i]);
                else if (args[i] == "--web-cert" && i + 1 < args.Length) options.WebCertPath = args[++i];
                else if (args[i] == "--web-cert-password" && i + 1 < args.Length) options.WebCertPassword = args[++i];
                else if (args[i] == "--data" && i + 1 < args.Length) options.DataDir = args[++i];
                else if (args[i] == "--combat-ms" && i + 1 < args.Length) options.CombatIntervalMs = int.Parse(args[++i]);
                else if (args[i] == "--log" && i + 1 < args.Length) options.LogPath = args[++i];
                else if (args[i] == "--aggro") options.Aggro = true;
                else if (args[i] == "--content" && i + 1 < args.Length) options.ContentDir = args[++i];
                else if (args[i] == "--bridge-dir" && i + 1 < args.Length) options.BridgeDir = args[++i];
                else if (args[i] == "--bot-webhook" && i + 1 < args.Length) options.BotWebhook = args[++i];
                else if (args[i] == "--admins" && i + 1 < args.Length) options.Admins = SplitNames(args[++i]);
                else if (args[i] == "--bot-players" && i + 1 < args.Length) options.BotPlayers = SplitNames(args[++i]);
                else if (args[i] == "--local-trusted" && i + 1 < args.Length) options.LocalTrusted = SplitNames(args[++i]);
                else if (args[i] == "--trusted-addresses" && i + 1 < args.Length) options.TrustedAddresses = ParseTrustedAddresses(args[++i]);
            }

            if (string.IsNullOrWhiteSpace(options.ContentDir))
            {
                options.ContentDir = FindOrDefaultDir("content");
            }

            if (string.IsNullOrWhiteSpace(options.BridgeDir))
            {
                options.BridgeDir = Path.Combine(Directory.GetCurrentDirectory(), "bridge");
            }

            return options;
        }

        public static List<string> SplitNames(string? text)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return list;
            }

            foreach (var part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var name = part.Trim();
                if (name.Length > 0)
                {
                    list.Add(name);
                }
            }

            return list;
        }

        private static void ApplyEnv(ServerLaunchOptions options)
        {
            var admins = Environment.GetEnvironmentVariable("VZMUD_ADMINS");
            if (!string.IsNullOrWhiteSpace(admins))
            {
                options.Admins = SplitNames(admins);
            }

            var bots = Environment.GetEnvironmentVariable("VZMUD_BOT_PLAYERS");
            if (!string.IsNullOrWhiteSpace(bots))
            {
                options.BotPlayers = SplitNames(bots);
            }

            var trusted = Environment.GetEnvironmentVariable("VZMUD_LOCAL_TRUSTED");
            if (!string.IsNullOrWhiteSpace(trusted))
            {
                options.LocalTrusted = SplitNames(trusted);
            }

            var webhook = Environment.GetEnvironmentVariable("VZMUD_BOT_WEBHOOK");
            if (!string.IsNullOrWhiteSpace(webhook))
            {
                options.BotWebhook = webhook.Trim();
            }

            var content = Environment.GetEnvironmentVariable("VZMUD_CONTENT");
            if (!string.IsNullOrWhiteSpace(content))
            {
                options.ContentDir = content.Trim();
            }

            var bridge = Environment.GetEnvironmentVariable("VZMUD_BRIDGE_DIR");
            if (!string.IsNullOrWhiteSpace(bridge))
            {
                options.BridgeDir = bridge.Trim();
            }

            var web = Environment.GetEnvironmentVariable("VZMUD_WEB_PORT");
            if (!string.IsNullOrWhiteSpace(web) && int.TryParse(web, out var webPort) && webPort >= 0)
            {
                options.WebPort = webPort;
            }

            SetBind(Environment.GetEnvironmentVariable("VZMUD_TELNET_BIND"), v => options.TelnetBind = v);
            SetBind(Environment.GetEnvironmentVariable("VZMUD_JSON_BIND"), v => options.JsonBind = v);
            SetBind(Environment.GetEnvironmentVariable("VZMUD_WEB_BIND"), v => options.WebBind = v);
            var envTrusted = Environment.GetEnvironmentVariable("VZMUD_TRUSTED_ADDRESSES");
            if (!string.IsNullOrWhiteSpace(envTrusted)) options.TrustedAddresses = ParseTrustedAddresses(envTrusted);

            var trust = Environment.GetEnvironmentVariable("VZMUD_TRUST_LOOPBACK");
            if (!string.IsNullOrWhiteSpace(trust))
            {
                options.TrustLoopback = IsTruthy(trust);
            }

            var cert = Environment.GetEnvironmentVariable("VZMUD_WEB_CERT");
            if (!string.IsNullOrWhiteSpace(cert))
            {
                options.WebCertPath = cert.Trim();
            }

            var certPassword = Environment.GetEnvironmentVariable("VZMUD_WEB_CERT_PASSWORD");
            if (certPassword != null)
            {
                options.WebCertPassword = certPassword;
            }
        }

        public static Dictionary<string, List<string>> ParseTrustedAddresses(string? spec)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(spec)) return map;
            foreach (var entry in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                var name = entry.Substring(0, eq).Trim();
                var ips = entry.Substring(eq + 1).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                if (name.Length > 0 && ips.Count > 0) map[name] = ips;
            }
            return map;
        }

        private static void SetBind(string? value, Action<string> set)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                set(value.Trim());
            }
        }

        private static void ApplyConfigFile(ServerLaunchOptions options)
        {
            var path = FindConfigPath();
            if (path == null)
            {
                return;
            }

            try
            {
                var cfg = System.Text.Json.JsonSerializer.Deserialize<ServerConfigFile>(File.ReadAllText(path), new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (cfg == null)
                {
                    return;
                }

                if (cfg.Admins != null && cfg.Admins.Count > 0) options.Admins = cfg.Admins;
                if (cfg.BotPlayers != null && cfg.BotPlayers.Count > 0) options.BotPlayers = cfg.BotPlayers;
                if (cfg.LocalTrusted != null && cfg.LocalTrusted.Count > 0) options.LocalTrusted = cfg.LocalTrusted;
                if (!string.IsNullOrWhiteSpace(cfg.BotWebhook)) options.BotWebhook = cfg.BotWebhook.Trim();
                if (!string.IsNullOrWhiteSpace(cfg.ContentDir)) options.ContentDir = cfg.ContentDir.Trim();
                if (!string.IsNullOrWhiteSpace(cfg.BridgeDir)) options.BridgeDir = cfg.BridgeDir.Trim();
                if (cfg.WebPort.HasValue && cfg.WebPort.Value >= 0) options.WebPort = cfg.WebPort.Value;
                if (!string.IsNullOrWhiteSpace(cfg.TelnetBind)) options.TelnetBind = cfg.TelnetBind.Trim();
                if (!string.IsNullOrWhiteSpace(cfg.JsonBind)) options.JsonBind = cfg.JsonBind.Trim();
                if (!string.IsNullOrWhiteSpace(cfg.WebBind)) options.WebBind = cfg.WebBind.Trim();
                if (cfg.TrustLoopback.HasValue) options.TrustLoopback = cfg.TrustLoopback.Value;
                if (cfg.MinPasswordLength.HasValue && cfg.MinPasswordLength.Value > 0) options.MinPasswordLength = cfg.MinPasswordLength.Value;
                if (cfg.MaxConnectionsPerIp.HasValue && cfg.MaxConnectionsPerIp.Value > 0) options.MaxConnectionsPerIp = cfg.MaxConnectionsPerIp.Value;
                if (cfg.IdleTimeoutSec.HasValue && cfg.IdleTimeoutSec.Value > 0) options.IdleTimeoutSec = cfg.IdleTimeoutSec.Value;
                if (cfg.MaxMessageBytes.HasValue && cfg.MaxMessageBytes.Value > 0) options.MaxMessageBytes = cfg.MaxMessageBytes.Value;
                if (cfg.LoginMaxFailures.HasValue && cfg.LoginMaxFailures.Value > 0) options.LoginMaxFailures = cfg.LoginMaxFailures.Value;
                if (cfg.LoginLockSeconds.HasValue && cfg.LoginLockSeconds.Value > 0) options.LoginLockSeconds = cfg.LoginLockSeconds.Value;
                if (cfg.WebTokenDays.HasValue && cfg.WebTokenDays.Value > 0) options.WebTokenDays = cfg.WebTokenDays.Value;
                if (cfg.WebLinkDeadSeconds.HasValue && cfg.WebLinkDeadSeconds.Value > 0) options.WebLinkDeadSeconds = cfg.WebLinkDeadSeconds.Value;
                if (!string.IsNullOrWhiteSpace(cfg.WebCertPath)) options.WebCertPath = cfg.WebCertPath.Trim();
                if (cfg.WebCertPassword != null) options.WebCertPassword = cfg.WebCertPassword;
                if (cfg.TrustedAddresses != null) { options.TrustedAddresses = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); foreach (var kv in cfg.TrustedAddresses) options.TrustedAddresses[kv.Key] = kv.Value ?? new List<string>(); }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Could not read " + path + ": " + ex.Message);
            }
        }

        public static string? FindConfigPath()
        {
            foreach (var dir in PuttyLocator.WalkParents(Directory.GetCurrentDirectory()).Concat(PuttyLocator.WalkParents(AppContext.BaseDirectory)))
            {
                var live = Path.Combine(dir, "config", "server.json");
                if (File.Exists(live))
                {
                    return live;
                }

                var sample = Path.Combine(dir, "config", "server.sample.json");
                if (File.Exists(sample))
                {
                    return sample;
                }
            }

            return null;
        }

        public static string FindOrDefaultDir(string name)
        {
            foreach (var dir in PuttyLocator.WalkParents(Directory.GetCurrentDirectory()).Concat(PuttyLocator.WalkParents(AppContext.BaseDirectory)))
            {
                var candidate = Path.Combine(dir, name);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            return Path.Combine(Directory.GetCurrentDirectory(), name);
        }

        private sealed class ServerConfigFile
        {
            public List<string>? Admins { get; set; }
            public List<string>? BotPlayers { get; set; }
            public List<string>? LocalTrusted { get; set; }
            public string? BotWebhook { get; set; }
            public string? ContentDir { get; set; }
            public string? BridgeDir { get; set; }
            public int? WebPort { get; set; }
            public string? TelnetBind { get; set; }
            public string? JsonBind { get; set; }
            public string? WebBind { get; set; }
            public bool? TrustLoopback { get; set; }
            public int? MinPasswordLength { get; set; }
            public int? MaxConnectionsPerIp { get; set; }
            public int? IdleTimeoutSec { get; set; }
            public int? MaxMessageBytes { get; set; }
            public int? LoginMaxFailures { get; set; }
            public int? LoginLockSeconds { get; set; }
            public int? WebTokenDays { get; set; }
            public int? WebLinkDeadSeconds { get; set; }
            public string? WebCertPath { get; set; }
            public string? WebCertPassword { get; set; }
            public Dictionary<string, List<string>>? TrustedAddresses { get; set; }
        }

        public static bool IsTruthy(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var text = value.Trim().ToLowerInvariant();
            return text == "1" || text == "true" || text == "yes" || text == "on";
        }
    }

    /// <summary>Finds putty.exe under tools\ near the exe, walking up to the repository root, then PATH.</summary>
    public static class PuttyLocator
    {
        public static string? FindPutty(string baseDir, string? pathEnv = null)
        {
            foreach (var candidate in CandidatePaths(baseDir, pathEnv))
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        public static IEnumerable<string> CandidatePaths(string baseDir, string? pathEnv = null)
        {
            foreach (var dir in WalkParents(baseDir))
            {
                yield return Path.Combine(dir, "tools", "putty.exe");
                yield return Path.Combine(dir, "tools", "PuTTY", "putty.exe");
            }

            foreach (var dir in WalkParents(Directory.GetCurrentDirectory()))
            {
                yield return Path.Combine(dir, "tools", "putty.exe");
            }

            var path = pathEnv ?? Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return Path.Combine(dir.Trim(), "putty.exe");
                yield return Path.Combine(dir.Trim(), "putty");
            }
        }

        public static IEnumerable<string> WalkParents(string start)
        {
            if (string.IsNullOrWhiteSpace(start))
            {
                yield break;
            }

            DirectoryInfo? dir;
            try
            {
                dir = new DirectoryInfo(Path.GetFullPath(start));
            }
            catch (Exception)
            {
                yield break;
            }

            while (dir != null)
            {
                yield return dir.FullName;
                dir = dir.Parent;
            }
        }

        public static ProcessStartInfo ConnectStartInfo(string? puttyPath, int telnetPort)
        {
            if (!string.IsNullOrEmpty(puttyPath))
            {
                return new ProcessStartInfo
                {
                    FileName = puttyPath,
                    Arguments = "-load VzMud -telnet -P " + telnetPort + " 127.0.0.1",
                    UseShellExecute = true
                };
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c start \"VzMud\" telnet 127.0.0.1 " + telnetPort,
                    UseShellExecute = false
                };
            }

            return new ProcessStartInfo
            {
                FileName = "telnet",
                Arguments = "127.0.0.1 " + telnetPort,
                UseShellExecute = true
            };
        }
    }

    /// <summary>Process-wide single-instance guard for the tray launcher.</summary>
    public sealed class SingleInstanceGuard : IDisposable
    {
        private readonly Mutex _mutex;
        public bool IsPrimary { get; }

        public SingleInstanceGuard(string name)
        {
            _mutex = new Mutex(true, name, out var created);
            IsPrimary = created;
        }

        public void Dispose()
        {
            if (IsPrimary)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }

            _mutex.Dispose();
        }
    }

    /// <summary>Appends server console lines to a log file.</summary>
    public sealed class ServerLog : IDisposable
    {
        private readonly StreamWriter _writer;
        private readonly object _sync = new object();

        public ServerLog(string path)
        {
            Path = path;
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                AutoFlush = true
            };
        }

        public string Path { get; }

        public void WriteLine(string? text)
        {
            lock (_sync)
            {
                _writer.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + (text ?? ""));
            }
        }

        public void Dispose()
        {
            _writer.Dispose();
        }
    }

    /// <summary>Redirects Console output into a <see cref="ServerLog"/>.</summary>
    public sealed class LogTextWriter : TextWriter
    {
        private readonly ServerLog _log;
        private readonly TextWriter? _also;

        public LogTextWriter(ServerLog log, TextWriter? also = null)
        {
            _log = log;
            _also = also;
        }

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void WriteLine(string? value)
        {
            _log.WriteLine(value);
            _also?.WriteLine(value);
        }

        public override void Write(char value)
        {
            if (value == '\n')
            {
                WriteLine("");
            }
        }
    }
}
