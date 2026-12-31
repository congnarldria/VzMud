using System.Net.Sockets;
using System.Text;
using Game.Server;

namespace Game.Tests;

public class TcpPlaythroughTests
{
    [Fact]
    public async Task Two_players_login_party_explore_fight_and_loot_over_tcp()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        await using var host = new GameServerHost(0, 0, dataDir, seed: 11, combatIntervalMs: 400);
        await host.StartAsync();

        using var a = new TelnetTestClient();
        using var b = new TelnetTestClient();
        await a.ConnectAsync("127.0.0.1", host.TelnetPort);
        await b.ConnectAsync("127.0.0.1", host.TelnetPort);

        await a.LoginAsync("測試甲", "pass-a");
        await b.LoginAsync("測試乙", "pass-b");

        await a.SendAsync("invite 測試乙");
        await b.WaitForAsync("invited");
        await b.SendAsync("accept");
        await a.WaitForAsync("joined");

        await a.SendAsync("enter");
        await a.WaitForAsync("dark dungeon");
        await a.SendAsync("e");
        await a.WaitForAsync("(2,1)");
        await a.SendAsync("e");
        var room = await a.WaitForAsync("Goblin");
        Assert.DoesNotContain("Combat begins", room);
        Assert.Contains("(goblin)", room);
        await a.SendAsync("kill g");
        var battleText = await a.WaitForAsync("[Combat]");
        Assert.Contains("[Combat]", battleText);

        await a.SendAsync("auto");
        await b.SendAsync("auto");
        var victory = await a.WaitForAsync("Victory", TimeSpan.FromSeconds(25));
        Assert.Contains("corpse", victory);

        await a.SendAsync("manual");
        await b.SendAsync("manual");
        await a.SendAsync("get all");
        await a.SendAsync("score");
        var after = await a.WaitForAsync("Gold");
        Assert.Contains("Gold", after);
    }

    [Fact]
    public async Task Login_name_is_case_insensitive()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-case-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        await using var host = new GameServerHost(0, 0, dataDir, seed: 12);
        await host.StartAsync();

        using (var first = new TelnetTestClient())
        {
            await first.ConnectAsync("127.0.0.1", host.TelnetPort);
            await first.LoginAsync("CaseHero", "pass-c");
            await first.SendAsync("quit");
            await first.WaitForAsync("Goodbye");
        }

        using var second = new TelnetTestClient();
        await second.ConnectAsync("127.0.0.1", host.TelnetPort);
        await second.LoginAsync("casehero", "pass-c");
        await second.SendAsync("WHO");
        var who = await second.WaitForAsync("CaseHero");
        Assert.Contains("CaseHero", who);
    }

    [Fact]
    public async Task Alias_delete_and_map_alias_persist_over_tcp()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "mudrpg-alias-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        await using var host = new GameServerHost(0, 0, dataDir, seed: 13);
        await host.StartAsync();

        using (var first = new TelnetTestClient())
        {
            await first.ConnectAsync("127.0.0.1", host.TelnetPort);
            await first.LoginAsync("AliasHero", "pass-a");
            await first.SendAsync("alias m map");
            await first.WaitForAsync("Alias m = map");
            await first.SendAsync("map");
            var town = await first.WaitForAsync("[Minimap town]");
            Assert.Contains("[Minimap town]", town);
            await first.SendAsync("enter");
            await first.WaitForAsync("dark dungeon");
            await first.SendAsync("m");
            var dungeon = await first.WaitForAsync("[Minimap dungeon:1]");
            Assert.Contains("[Minimap dungeon:1]", dungeon);
            await first.SendAsync("quit");
            await first.WaitForAsync("Goodbye");
        }

        using (var second = new TelnetTestClient())
        {
            await second.ConnectAsync("127.0.0.1", host.TelnetPort);
            await second.LoginAsync("aliashero", "pass-a");
            await second.SendAsync("alias");
            var listed = await second.WaitForAsync("m = map");
            Assert.Contains("m = map", listed);
            await second.SendAsync("ALIAS -D M");
            await second.WaitForAsync("Deleted alias M");
            await second.SendAsync("quit");
            await second.WaitForAsync("Goodbye");
        }

        using var third = new TelnetTestClient();
        await third.ConnectAsync("127.0.0.1", host.TelnetPort);
        await third.LoginAsync("AliasHero", "pass-a");
        await third.SendAsync("alias");
        var empty = await third.WaitForAsync("You have no aliases");
        Assert.Contains("You have no aliases", empty);
        await third.SendAsync("alias -d m");
        var missing = await third.WaitForAsync("No alias named m");
        Assert.Contains("No alias named m", missing);
    }

}
