using Game.Server;

// 遊戲伺服器進入點。預設 telnet 4000、JSON 4001。
var options = ServerLaunchOptions.FromArgs(args);

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine(Game.Core.Loc.T("en", "server.start"));
Console.WriteLine(Game.Core.Loc.F("en", "server.data", options.DataDir));
Console.WriteLine("Content directory: " + options.ContentDir);
Console.WriteLine("Bridge directory: " + options.BridgeDir);
Console.WriteLine(Game.Core.Loc.T("en", "server.key"));

await using var host = new GameServerHost(options.TelnetPort, options.JsonPort, options.DataDir, combatIntervalMs: options.CombatIntervalMs, aggro: options.Aggro, launch: options);
await host.StartAsync();
Console.WriteLine(Game.Core.Loc.F("en", "server.telnet", host.TelnetPort));
Console.WriteLine(Game.Core.Loc.T("en", "server.stop"));

var exit = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exit.TrySetResult();
};
await exit.Task;
await host.StopAsync();
