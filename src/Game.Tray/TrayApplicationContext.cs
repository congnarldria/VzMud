using System.Diagnostics;
using Game.Server;

namespace Game.Tray
{
    /// <summary>Thin WinForms tray host. Server rules stay in Game.Server / Game.Core.</summary>
    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly ServerLaunchOptions _options;
        private readonly ServerLog _log;
        private readonly NotifyIcon _icon;
        private readonly System.Windows.Forms.Timer _timer;
        private GameServerHost? _host;
        private readonly TextWriter _oldOut;
        private readonly TextWriter _oldErr;

        public TrayApplicationContext(ServerLaunchOptions options)
        {
            _options = options;
            _log = new ServerLog(options.LogPath);
            _oldOut = Console.Out;
            _oldErr = Console.Error;
            var writer = new LogTextWriter(_log);
            Console.SetOut(writer);
            Console.SetError(writer);

            _icon = new NotifyIcon
            {
                Icon = TrayIconFactory.Create(),
                Visible = true,
                Text = Tooltip(0)
            };
            _icon.ContextMenuStrip = BuildMenu();
            _icon.DoubleClick += (_, _) => Connect();

            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += (_, _) => RefreshTooltip();
            _timer.Start();

            StartServer();
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Connect", null, (_, _) => Connect());
            menu.Items.Add("Open log", null, (_, _) => OpenPath(_options.LogPath));
            menu.Items.Add("Open data folder", null, (_, _) => OpenPath(_options.DataDir));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Exit());
            return menu;
        }

        private async void StartServer()
        {
            try
            {
                Directory.CreateDirectory(_options.DataDir);
                _host = new GameServerHost(_options.TelnetPort, _options.JsonPort, _options.DataDir, combatIntervalMs: _options.CombatIntervalMs, aggro: _options.Aggro, launch: _options);
                await _host.StartAsync();
                _log.WriteLine("Tray host started on telnet " + _host.TelnetPort);
                RefreshTooltip();
            }
            catch (Exception ex)
            {
                _log.WriteLine("Failed to start server: " + ex.Message);
                MessageBox.Show("Could not start the VzMud server:\n" + ex.Message, "VzMud", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Exit();
            }
        }

        private void Connect()
        {
            var port = _host?.TelnetPort ?? _options.TelnetPort;
            var putty = PuttyLocator.FindPutty(AppContext.BaseDirectory);
            try
            {
                Process.Start(PuttyLocator.ConnectStartInfo(putty, port));
            }
            catch (Exception ex)
            {
                _log.WriteLine("Connect failed: " + ex.Message);
                MessageBox.Show("Could not launch a client:\n" + ex.Message, "VzMud", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void OpenPath(string path)
        {
            try
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                    return;
                }

                var dir = File.Exists(path) ? path : Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
            }
            catch (Exception)
            {
            }
        }

        private void RefreshTooltip()
        {
            var players = _host?.OnlineCount ?? 0;
            var port = _host?.TelnetPort ?? _options.TelnetPort;
            var text = Tooltip(players, port);
            if (text.Length > 63)
            {
                text = text.Substring(0, 63);
            }

            _icon.Text = text;
        }

        private static string Tooltip(int players, int port = 4000)
        {
            return "VzMud server - port " + port + ", " + players + " players online";
        }

        private async void Exit()
        {
            _timer.Stop();
            try
            {
                if (_host != null)
                {
                    await _host.StopAsync();
                    await _host.DisposeAsync();
                    _host = null;
                }
            }
            catch (Exception ex)
            {
                _log.WriteLine("Stop failed: " + ex.Message);
            }

            _icon.Visible = false;
            _icon.Dispose();
            Console.SetOut(_oldOut);
            Console.SetError(_oldErr);
            _log.WriteLine("Tray host stopped.");
            _log.Dispose();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _icon.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
