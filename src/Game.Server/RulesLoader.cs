using System.Reflection;
using System.Runtime.Loader;
using Game.Core;

namespace Game.Server
{
    /// <summary>Loads Game.Rules from a shadow copy so the build output is never locked.</summary>
    public sealed class RulesLoader : IDisposable
    {
        private readonly object _sync = new object();
        private RulesLoadContext? _context;
        private IGameRulesPlugin? _plugin;
        private string? _shadowDir;

        public string? PluginPath { get; private set; }
        public string? LastError { get; private set; }
        public int LoadCount { get; private set; }

        public IGameWorld Load(WorldState state)
        {
            lock (_sync)
            {
                var world = LoadUnlocked(state, keepOldOnFailure: false);
                if (world == null)
                {
                    throw new InvalidOperationException(LastError ?? "Game.Rules failed to load.");
                }

                return world;
            }
        }

        public string? Reload(WorldState state, out IGameWorld? world)
        {
            lock (_sync)
            {
                world = LoadUnlocked(state, keepOldOnFailure: true);
                if (world == null || LastError != null)
                {
                    world = null;
                    return LastError ?? "Game.Rules reload failed.";
                }

                return null;
            }
        }

        public void Dispose()
        {
            UnloadUnlocked();
        }

        public static string? FindPluginPath()
        {
            var env = Environment.GetEnvironmentVariable("VZMUD_RULES_DLL");
            if (!string.IsNullOrWhiteSpace(env))
            {
                return Path.GetFullPath(env);
            }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                foreach (var config in new[] { "Debug", "Release" })
                {
                    var candidate = Path.Combine(dir.FullName, "src", "Game.Rules", "bin", config, "net8.0", "Game.Rules.dll");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }

                dir = dir.Parent;
            }

            var local = Path.Combine(AppContext.BaseDirectory, "Game.Rules.dll");
            return File.Exists(local) ? local : null;
        }

        private IGameWorld? LoadUnlocked(WorldState state, bool keepOldOnFailure)
        {
            var previousError = LastError;
            LastError = null;
            var source = FindPluginPath();
            if (source == null)
            {
                LastError = "Game.Rules.dll was not found. Build src/Game.Rules first.";
                return null;
            }

            PluginPath = source;
            string shadow;
            try
            {
                shadow = ShadowCopy(source);
            }
            catch (Exception ex)
            {
                LastError = "Could not shadow-copy Game.Rules: " + ex.Message;
                return null;
            }

            RulesLoadContext? nextContext = null;
            try
            {
                nextContext = new RulesLoadContext(Path.Combine(shadow, "Game.Rules.dll"));
                var assembly = nextContext.LoadFromAssemblyPath(Path.Combine(shadow, "Game.Rules.dll"));
                var type = assembly.GetType("Game.Core.RulesPlugin");
                if (type == null)
                {
                    throw new InvalidOperationException("Game.Core.RulesPlugin was not found.");
                }

                var plugin = Activator.CreateInstance(type) as IGameRulesPlugin;
                if (plugin == null)
                {
                    throw new InvalidOperationException("RulesPlugin does not implement IGameRulesPlugin.");
                }

                var check = plugin.SelfCheck();
                if (!string.IsNullOrEmpty(check))
                {
                    throw new InvalidOperationException(check);
                }

                var world = plugin.Bind(state);
                var oldContext = _context;
                var oldShadow = _shadowDir;
                _context = nextContext;
                _plugin = plugin;
                _shadowDir = shadow;
                LoadCount++;
                LastError = null;
                UnloadContext(oldContext, oldShadow);
                return world;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                if (nextContext != null)
                {
                    UnloadContext(nextContext, shadow);
                }
                else
                {
                    TryDelete(shadow);
                }

                if (keepOldOnFailure)
                {
                    return null;
                }

                LastError = LastError ?? previousError;
                return null;
            }
        }

        private static string ShadowCopy(string sourceDll)
        {
            var sourceDir = Path.GetDirectoryName(sourceDll) ?? ".";
            var shadow = Path.Combine(Path.GetTempPath(), "vzmud-rules", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(shadow);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                var name = Path.GetFileName(file);
                if (string.Equals(name, "Game.Contracts.dll", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Game.Contracts.pdb", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var ext = Path.GetExtension(file);
                if (ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".pdb", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, Path.Combine(shadow, name), true);
                }
            }

            if (!File.Exists(Path.Combine(shadow, "Game.Rules.dll")))
            {
                throw new FileNotFoundException("Shadow copy is missing Game.Rules.dll.");
            }

            return shadow;
        }

        private void UnloadUnlocked()
        {
            UnloadContext(_context, _shadowDir);
            _context = null;
            _plugin = null;
            _shadowDir = null;
        }

        private static void UnloadContext(RulesLoadContext? context, string? shadow)
        {
            if (context != null)
            {
                var weak = new WeakReference(context);
                context.Unload();
                for (var i = 0; i < 8 && weak.IsAlive; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
            }

            TryDelete(shadow);
        }

        private static void TryDelete(string? dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return;
            }

            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private sealed class RulesLoadContext : AssemblyLoadContext
        {
            private readonly AssemblyDependencyResolver _resolver;

            public RulesLoadContext(string pluginPath) : base(isCollectible: true)
            {
                _resolver = new AssemblyDependencyResolver(pluginPath);
            }

            protected override Assembly? Load(AssemblyName assemblyName)
            {
                if (string.Equals(assemblyName.Name, "Game.Contracts", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var path = _resolver.ResolveAssemblyToPath(assemblyName);
                return path != null ? LoadFromAssemblyPath(path) : null;
            }
        }
    }

    /// <summary>Debounced watcher for Game.Rules build output.</summary>
    public sealed class RulesWatcher : IDisposable
    {
        private readonly FileSystemWatcher? _watcher;
        private readonly Timer _debounce;
        private readonly Action _reload;
        private bool _disposed;

        public RulesWatcher(string pluginPath, Action reload)
        {
            _reload = reload;
            _debounce = new Timer(_ => _reload(), null, Timeout.Infinite, Timeout.Infinite);
            var dir = Path.GetDirectoryName(pluginPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return;
            }

            _watcher = new FileSystemWatcher(dir)
            {
                Filter = "Game.Rules.*",
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnChanged;
            _watcher.Created += OnChanged;
            _watcher.Renamed += OnChanged;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _watcher?.Dispose();
            _debounce.Dispose();
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            _debounce.Change(500, Timeout.Infinite);
        }
    }
}
