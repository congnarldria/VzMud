using Game.Server;

namespace Game.Tests;

public class CodeReloadTests
{
    [Fact]
    public async Task Reload_code_keeps_telnet_session_and_position()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-reload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var launch = new ServerLaunchOptions
        {
            Admins = new List<string> { "ReloadAdmin" },
            EnableLiveServices = false
        };
        await using var host = new GameServerHost(0, 0, dataDir, seed: 81, combatIntervalMs: 400, launch: launch);
        host.World.Admins.Add("ReloadAdmin");
        await host.StartAsync();

        using var client = new TelnetTestClient();
        await client.ConnectAsync("127.0.0.1", host.TelnetPort);
        await client.LoginAsync("ReloadAdmin", "pass-r");
        await client.SendAsync("enter");
        await client.WaitForAsync("dark dungeon");
        await client.SendAsync("e");
        await client.WaitForAsync("(2,1)");

        var before = host.World.GetPlayer("ReloadAdmin");
        Assert.NotNull(before);
        Assert.Equal(2, before!.Character.X);
        var loads = host.RulesLoadCount;

        var error = host.ReloadCodeNow();
        Assert.Null(error);
        Assert.True(host.RulesLoadCount > loads);

        var after = host.World.GetPlayer("ReloadAdmin");
        Assert.NotNull(after);
        Assert.Equal(2, after!.Character.X);
        Assert.True(after.Online);

        await client.SendAsync("look");
        var look = await client.WaitForAsync("(2,1)");
        Assert.Contains("(2,1)", look);
        await client.SendAsync("score");
        var score = await client.WaitForAsync("Gold");
        Assert.Contains("Gold", score);
    }

    [Fact]
    public async Task Failed_code_reload_keeps_the_previous_plugin()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-reload-fail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        await using var host = new GameServerHost(0, 0, dataDir, seed: 82, combatIntervalMs: 400);
        await host.StartAsync();

        using var client = new TelnetTestClient();
        await client.ConnectAsync("127.0.0.1", host.TelnetPort);
        await client.LoginAsync("StayUp", "pass-s");
        await client.SendAsync("look");
        await client.WaitForAsync("Town Square");

        var previous = Environment.GetEnvironmentVariable("VZMUD_RULES_DLL");
        var bogus = Path.Combine(Path.GetTempPath(), "vzmud-missing-rules-" + Guid.NewGuid().ToString("N"), "Game.Rules.dll");
        Environment.SetEnvironmentVariable("VZMUD_RULES_DLL", bogus);
        try
        {
            var error = host.ReloadCodeNow();
            Assert.False(string.IsNullOrWhiteSpace(error));
            Assert.NotNull(host.World.GetPlayer("StayUp"));
            await client.SendAsync("who");
            var who = await client.WaitForAsync("StayUp");
            Assert.Contains("StayUp", who);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VZMUD_RULES_DLL", previous);
        }
    }

    [Fact]
    public async Task Building_rules_while_plugin_is_loaded_does_not_lock_the_output()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-reload-build-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        await using var host = new GameServerHost(0, 0, dataDir, seed: 83);
        var plugin = RulesLoader.FindPluginPath();
        Assert.False(string.IsNullOrWhiteSpace(plugin));
        Assert.True(File.Exists(plugin));

        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = "build src/Game.Rules/Game.Rules.csproj -nologo --no-restore",
            WorkingDirectory = FindRepoRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        var output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
        proc.WaitForExit(120000);
        Assert.True(proc.ExitCode == 0, output);
        Assert.NotNull(host.World.Content);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MudRpg.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return Directory.GetCurrentDirectory();
    }
}
