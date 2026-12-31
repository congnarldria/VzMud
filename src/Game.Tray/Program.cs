using Game.Server;

namespace Game.Tray
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();
            using var guard = new SingleInstanceGuard(@"Local\VzMud.Server.Tray");
            if (!guard.IsPrimary)
            {
                MessageBox.Show("VzMud server is already running in the tray.", "VzMud", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.Run(new TrayApplicationContext(ServerLaunchOptions.FromArgs(args)));
        }
    }
}
