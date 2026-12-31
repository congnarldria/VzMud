using Game.Server;

// 遊戲伺服器進入點。預設 telnet 4000、JSON 4001。
var telnetPort = 4000;
var jsonPort = 4001;
var dataDir = Path.Combine(AppContext.BaseDirectory, "data", "players");
var combatMs = Game.Core.GameWorld.DefaultCombatIntervalMs;
var envCombat = Environment.GetEnvironmentVariable("VZMUD_COMBAT_MS");
if (!string.IsNullOrWhiteSpace(envCombat) && int.TryParse(envCombat, out var parsedCombat) && parsedCombat > 0)
{
    combatMs = parsedCombat;
}

var aggro = ServerLaunchOptions.IsTruthy(Environment.GetEnvironmentVariable("VZMUD_AGGRO"));

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--telnet-port" && i + 1 < args.Length) telnetPort = int.Parse(args[++i]);
    else if (args[i] == "--json-port" && i + 1 < args.Length) jsonPort = int.Parse(args[++i]);
    else if (args[i] == "--data" && i + 1 < args.Length) dataDir = args[++i];
    else if (args[i] == "--combat-ms" && i + 1 < args.Length) combatMs = int.Parse(args[++i]);
    else if (args[i] == "--aggro") aggro = true;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine(Game.Core.Loc.T("en", "server.start"));
Console.WriteLine(Game.Core.Loc.F("en", "server.data", dataDir));
Console.WriteLine(Game.Core.Loc.T("en", "server.key"));

await using var host = new GameServerHost(telnetPort, jsonPort, dataDir, combatIntervalMs: combatMs, aggro: aggro);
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
