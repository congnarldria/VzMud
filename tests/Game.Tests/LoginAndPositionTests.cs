using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class LoginAndPositionTests
{
    [Fact]
    public void Loopback_trusted_name_can_skip_password_lan_cannot()
    {
        var trusted = new[] { "cc" };
        Assert.True(LocalLogin.CanSkipPassword(IPAddress.Loopback, "cc", trusted, true, true));
        Assert.True(LocalLogin.CanSkipPassword(IPAddress.IPv6Loopback, "CC", trusted, true, true));
        Assert.True(LocalLogin.CanSkipPassword(IPAddress.Parse("::ffff:127.0.0.1"), "cc", trusted, true, true));
        Assert.False(LocalLogin.CanSkipPassword(IPAddress.Parse("172.30.0.2"), "cc", trusted, true, true));
        Assert.False(LocalLogin.CanSkipPassword(IPAddress.Loopback, "other", trusted, true, true));
        Assert.False(LocalLogin.CanSkipPassword(IPAddress.Loopback, "cc", trusted, false, true));
        Assert.False(LocalLogin.CanSkipPassword(IPAddress.Loopback, "cc", trusted, true, false));
        Assert.False(LocalLogin.IsLoopback(IPAddress.Parse("192.168.1.20")));
    }

    [Fact]
    public async Task Loopback_cc_logs_in_without_password_and_enter_auto_login_works()
    {
        var dataDir = NewDir("local-login");
        var launch = new ServerLaunchOptions { LocalTrusted = new List<string> { "cc" } };
        await using var host = new GameServerHost(0, 0, dataDir, seed: 61, launch: launch);
        await host.StartAsync();

        using (var trusted = new TelnetTestClient())
        {
            await trusted.ConnectAsync("127.0.0.1", host.TelnetPort);
            await trusted.WaitForAsync("Character name");
            await trusted.SendAsync("cc");
            var welcome = await trusted.WaitForAsync("Welcome back");
            Assert.DoesNotContain("Password:", welcome);
            await trusted.SendAsync("quit");
            await trusted.WaitForAsync("Goodbye");
        }

        using (var auto = new TelnetTestClient())
        {
            await auto.ConnectAsync("127.0.0.1", host.TelnetPort);
            await auto.WaitForAsync("Character name");
            await auto.SendAsync("");
            var welcome = await auto.WaitForAsync("Welcome back");
            Assert.Contains("cc", welcome);
            Assert.DoesNotContain("Password:", welcome);
        }

        using var guest = new TelnetTestClient();
        await guest.ConnectAsync("127.0.0.1", host.TelnetPort);
        await guest.WaitForAsync("Character name");
        await guest.SendAsync("Guest");
        await guest.WaitForAsync("Password:");
    }

    [Fact]
    public async Task Lan_connection_still_requires_password_for_cc()
    {
        var lan = FindLanAddress();
        Assert.False(string.IsNullOrWhiteSpace(lan));

        var dataDir = NewDir("lan-login");
        var launch = new ServerLaunchOptions { LocalTrusted = new List<string> { "cc" } };
        await using var host = new GameServerHost(0, 0, dataDir, seed: 62, launch: launch);
        await host.StartAsync();

        using (var local = new TelnetTestClient())
        {
            await local.ConnectAsync("127.0.0.1", host.TelnetPort);
            await local.WaitForAsync("Character name");
            await local.SendAsync("cc");
            await local.WaitForAsync("Welcome back");
            await local.SendAsync("quit");
            await local.WaitForAsync("Goodbye");
        }

        using var remote = new TelnetTestClient();
        await remote.ConnectAsync(lan!, host.TelnetPort);
        await remote.WaitForAsync("Character name");
        await remote.SendAsync("cc");
        var prompt = await remote.WaitForAsync("Password:");
        Assert.Contains("Password:", prompt);
        await remote.SendAsync("not-the-password");
        var failed = await remote.WaitForAsync("Login failed");
        Assert.Contains("Wrong password", failed);
    }

    [Fact]
    public void Last_dungeon_tile_and_facing_restore_and_invalid_tile_falls_back_to_town()
    {
        var world = new GameWorld(63);
        world.Join(Character.CreateNew("Walker"));
        world.ExecuteText("Walker", "enter");
        world.ExecuteText("Walker", "e");
        world.ExecuteText("Walker", "e");
        var saved = world.ExportCharacter("Walker")!;
        Assert.Equal("dungeon:1", saved.MapId);
        Assert.Equal(3, saved.X);
        Assert.Equal(1, saved.Y);
        var facing = saved.Facing;

        var again = new GameWorld(64);
        again.Join(saved);
        var restored = again.GetPlayer("Walker")!;
        Assert.Equal(AreaKind.Dungeon, restored.Character.Area);
        Assert.Equal(3, restored.Character.X);
        Assert.Equal(1, restored.Character.Y);
        Assert.Equal(facing, restored.Character.Facing);
        var look = again.ExecuteText("Walker", "look");
        Assert.Contains(look.Messages, m => m.Text.Contains("(3,1)"));

        saved.X = 0;
        saved.Y = 0;
        saved.MapId = "dungeon:1";
        saved.Area = AreaKind.Dungeon;
        var fallback = new GameWorld(65);
        fallback.Join(saved);
        var town = fallback.GetPlayer("Walker")!;
        Assert.Equal(AreaKind.Town, town.Character.Area);
        Assert.Equal(TownRoom.Square, town.Character.TownRoom);
        Assert.Equal("town", town.Character.MapId);
    }

    [Fact]
    public async Task Position_survives_logout_and_server_restart()
    {
        var dataDir = NewDir("pos-restart");
        await using (var host = new GameServerHost(0, 0, dataDir, seed: 66))
        {
            await host.StartAsync();
            using var client = new TelnetTestClient();
            await client.ConnectAsync("127.0.0.1", host.TelnetPort);
            await client.LoginAsync("Returner", "password-r");
            await client.SendAsync("enter");
            await client.WaitForAsync("dark dungeon");
            await client.SendAsync("e");
            await client.WaitForAsync("(2,1)");
            await client.SendAsync("quit");
            await client.WaitForAsync("Goodbye");
            await host.StopAsync();
        }

        await using var restarted = new GameServerHost(0, 0, dataDir, seed: 67);
        await restarted.StartAsync();
        using var again = new TelnetTestClient();
        await again.ConnectAsync("127.0.0.1", restarted.TelnetPort);
        await again.LoginAsync("Returner", "password-r");
        var look = await again.WaitForAsync("(2,1)");
        Assert.Contains("(2,1)", look);
        Assert.Contains("Dungeon", look);
    }

    private static string NewDir(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-" + prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string? FindLanAddress()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(address.Address))
                {
                    return address.Address.ToString();
                }
            }
        }

        return null;
    }
}
