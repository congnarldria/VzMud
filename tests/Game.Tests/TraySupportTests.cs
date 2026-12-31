using Game.Server;

namespace Game.Tests;

public class TraySupportTests
{
    [Fact]
    public void Launch_options_parse_ports_data_and_combat_interval()
    {
        var options = ServerLaunchOptions.FromArgs(new[]
        {
            "--telnet-port", "4100",
            "--json-port", "4101",
            "--data", "/tmp/vzmud-data",
            "--combat-ms", "1600",
            "--log", "/tmp/vzmud.log",
            "--aggro"
        });

        Assert.Equal(4100, options.TelnetPort);
        Assert.Equal(4101, options.JsonPort);
        Assert.Equal("/tmp/vzmud-data", options.DataDir);
        Assert.Equal(1600, options.CombatIntervalMs);
        Assert.Equal("/tmp/vzmud.log", options.LogPath);
        Assert.True(options.Aggro);
        Assert.False(ServerLaunchOptions.FromArgs(Array.Empty<string>()).Aggro);
    }

    [Fact]
    public void Putty_locator_prefers_tools_folder_then_path()
    {
        var root = Path.Combine(Path.GetTempPath(), "vzmud-putty-" + Guid.NewGuid().ToString("N"));
        var tools = Path.Combine(root, "tools");
        Directory.CreateDirectory(tools);
        var putty = Path.Combine(tools, "putty.exe");
        File.WriteAllText(putty, "fake");
        try
        {
            var found = PuttyLocator.FindPutty(root, pathEnv: "");
            Assert.Equal(putty, found);

            var start = PuttyLocator.ConnectStartInfo(found, 4000);
            Assert.Equal(putty, start.FileName);
            Assert.Contains("VzMud", start.Arguments);
            Assert.Contains("4000", start.Arguments);
            Assert.Contains("127.0.0.1", start.Arguments);

            var telnet = PuttyLocator.ConnectStartInfo(null, 4000);
            Assert.Contains("4000", telnet.Arguments + telnet.FileName);
            Assert.Contains("127.0.0.1", telnet.Arguments + telnet.FileName);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Putty_locator_walks_up_to_repository_tools_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "vzmud-putty-root-" + Guid.NewGuid().ToString("N"));
        var nested = Path.Combine(root, "src", "Game.Tray", "bin", "Debug");
        var tools = Path.Combine(root, "tools");
        Directory.CreateDirectory(nested);
        Directory.CreateDirectory(tools);
        var putty = Path.Combine(tools, "putty.exe");
        File.WriteAllText(putty, "fake");
        try
        {
            var found = PuttyLocator.FindPutty(nested, pathEnv: "");
            Assert.Equal(putty, found);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Single_instance_guard_allows_only_the_first_owner()
    {
        var name = @"Local\VzMud.Test." + Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceGuard(name);
        Assert.True(first.IsPrimary);
        using var second = new SingleInstanceGuard(name);
        Assert.False(second.IsPrimary);
    }

    [Fact]
    public void Server_log_writes_lines_to_the_log_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "vzmud-log-" + Guid.NewGuid().ToString("N"), "server.log");
        using (var log = new ServerLog(path))
        {
            log.WriteLine("hello tray");
        }

        var text = File.ReadAllText(path);
        Assert.Contains("hello tray", text);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }
}
