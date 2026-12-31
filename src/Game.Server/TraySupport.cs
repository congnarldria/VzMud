using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Game.Server
{
    /// <summary>Launch settings shared by the console server and the Windows tray host.</summary>
    public sealed class ServerLaunchOptions
    {
        public int TelnetPort { get; set; } = 4000;
        public int JsonPort { get; set; } = 4001;
        public string DataDir { get; set; } = DefaultDataDir();
        public int CombatIntervalMs { get; set; } = Game.Core.GameConstants.DefaultCombatIntervalMs;
        public bool Aggro { get; set; }
        public string LogPath { get; set; } = DefaultLogPath();
        public string ContentDir { get; set; } = "";
        public string BridgeDir { get; set; } = "";
        public string BotWebhook { get; set; } = DefaultBotWebhook;
        public List<string> Admins { get; set; } = new List<string>();
        public List<string> BotPlayers { get; set; } = new List<string>();
        public List<string> LocalTrusted { get; set; } = new List<string>();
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
            ApplyConfigFile(options);
            ApplyEnv(options);

            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == "--telnet-port" && i + 1 < args.Length) options.TelnetPort = int.Parse(args[++i]);
                else if (args[i] == "--json-port" && i + 1 < args.Length) options.JsonPort = int.Parse(args[++i]);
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
