using Game.Server;

// 遊戲伺服器進入點。預設 telnet 4000、JSON 4001。
var telnetPort = 4000;
var jsonPort = 4001;
var dataDir = Path.Combine(AppContext.BaseDirectory, "data", "players");

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--telnet-port" && i + 1 < args.Length) telnetPort = int.Parse(args[++i]);
    else if (args[i] == "--json-port" && i + 1 < args.Length) jsonPort = int.Parse(args[++i]);
    else if (args[i] == "--data" && i + 1 < args.Length) dataDir = args[++i];
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("啟動地城戰棋伺服器…");
Console.WriteLine("資料目錄：" + dataDir);
Console.WriteLine("AI 金鑰請放環境變數 MUD_AI_API_KEY，不要寫進程式。");

await using var host = new GameServerHost(telnetPort, jsonPort, dataDir);
await host.StartAsync();
Console.WriteLine("Windows 10 可用： telnet localhost " + host.TelnetPort);
Console.WriteLine("按 Ctrl+C 結束。");

var exit = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exit.TrySetResult();
};
await exit.Task;
await host.StopAsync();
