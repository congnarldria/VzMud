using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class WebAndSecurityTests
{
    private static string NewDir(string prefix)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-" + prefix + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task<string> ReceiveWsTextAsync(ClientWebSocket ws)
    {
        var buf = new byte[16384];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, CancellationToken.None);
            ms.Write(buf, 0, r.Count);
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    private static async Task SendWsJsonAsync(ClientWebSocket ws, object payload)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    [Fact]
    public async Task Web_serves_tap_ui_protocol_docs_and_never_skips_password_on_loopback()
    {
        var dir = NewDir("web-sec");
        var launch = new ServerLaunchOptions
        {
            WebPort = 0,
            WebBind = "127.0.0.1",
            TrustLoopback = true,
            LocalTrusted = new List<string> { "cc" }
        };
        // Pick an ephemeral free port for WebPort since GameServerHost starts web when _webPort > 0
        int freePort;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            freePort = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        launch.WebPort = freePort;

        await using var host = new GameServerHost(0, 0, dir, seed: 401, launch: launch);
        await host.StartAsync();

        using var http = new HttpClient();
        var html = await http.GetStringAsync($"http://127.0.0.1:{host.WebPort}/");
        Assert.Contains("VzMud", html);
        Assert.Contains("/docs/protocol", html);

        var docs = await http.GetStringAsync($"http://127.0.0.1:{host.WebPort}/docs/protocol");
        Assert.Contains("JSON", docs);

        // WebSocket MUST NOT allow empty password for localTrusted 'cc' even from 127.0.0.1
        using var wsBad = new ClientWebSocket();
        await wsBad.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
        var hello = await ReceiveWsTextAsync(wsBad);
        Assert.Contains("hello", hello);

        await SendWsJsonAsync(wsBad, new { op = "login", name = "cc", password = "" });
        string authFail = "";
        for (var i = 0; i < 4; i++)
        {
            var msg = await ReceiveWsTextAsync(wsBad);
            if (msg.Contains("\"type\":\"auth\"")) { authFail = msg; break; }
        }
        Assert.Contains("\"ok\":false", authFail);

        // Login with valid 8+ char password + remember:true issues a token
        await SendWsJsonAsync(wsBad, new { op = "login", name = "PhoneHero", password = "strongpass1", remember = true });
        string token = "";
        for (var i = 0; i < 8; i++)
        {
            var msg = await ReceiveWsTextAsync(wsBad);
            if (msg.Contains("\"type\":\"auth\"") && msg.Contains("\"ok\":true"))
            {
                using var doc = JsonDocument.Parse(msg);
                token = doc.RootElement.GetProperty("token").GetString() ?? "";
                break;
            }
        }
        Assert.True(token.Length >= 32, "Expected issued remember-me token");

        // Disconnect and resume with token
        await SendWsJsonAsync(wsBad, new { op = "cmd", text = "quit" });
        await Task.Delay(100);

        using var wsResume = new ClientWebSocket();
        await wsResume.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
        _ = await ReceiveWsTextAsync(wsResume); // hello
        await SendWsJsonAsync(wsResume, new { op = "resume", token });
        var resumedOk = false;
        for (var i = 0; i < 6; i++)
        {
            var msg = await ReceiveWsTextAsync(wsResume);
            if (msg.Contains("\"resumed\":true")) { resumedOk = true; break; }
        }
        Assert.True(resumedOk);

        // logout all revokes the token
        await SendWsJsonAsync(wsResume, new { op = "cmd", text = "logout all" });
        await Task.Delay(100);
        await SendWsJsonAsync(wsResume, new { op = "cmd", text = "quit" });
        await Task.Delay(100);

        using var wsAfter = new ClientWebSocket();
        await wsAfter.ConnectAsync(new Uri($"ws://127.0.0.1:{host.WebPort}/ws"), CancellationToken.None);
        _ = await ReceiveWsTextAsync(wsAfter);
        await SendWsJsonAsync(wsAfter, new { op = "resume", token });
        var revoked = false;
        for (var i = 0; i < 4; i++)
        {
            var msg = await ReceiveWsTextAsync(wsAfter);
            if (msg.Contains("\"ok\":false")) { revoked = true; break; }
        }
        Assert.True(revoked);
    }

    [Fact]
    public void LoginGuard_rate_limits_after_max_failures()
    {
        var guard = new LoginGuard(3, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(15));
        var ip = IPAddress.Parse("192.168.1.50");
        Assert.False(guard.IsBlocked(ip, "Alice", out _));
        guard.Fail(ip, "Alice");
        guard.Fail(ip, "Alice");
        guard.Fail(ip, "Alice");
        Assert.True(guard.IsBlocked(ip, "Alice", out var wait));
        Assert.True(wait.TotalSeconds > 0);
    }

    [Fact]
    public async Task Json_port_accepts_api_token_and_help_script_works_bilingually()
    {
        var dir = NewDir("json-api");
        await using var host = new GameServerHost(0, 0, dir, seed: 402);
        await host.StartAsync();

        // Register via telnet and run 'api token' + 'help script'
        string token;
        using (var t = new TelnetTestClient())
        {
            await t.ConnectAsync("127.0.0.1", host.TelnetPort);
            await t.LoginAsync("Botter", "scriptpass1");
            await t.SendAsync("help script");
            var hs = await t.WaitForAsync("4001");
            Assert.Contains("Python", hs);

            await t.SendAsync("api token");
            var tokLine = await t.WaitForAsync("Token (save it now):");
            var idx = tokLine.IndexOf("Token (save it now):", StringComparison.Ordinal);
            token = tokLine.Substring(idx + "Token (save it now):".Length).Trim().Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
            Assert.True(token.Length >= 32);

            await t.SendAsync("quit");
            await t.WaitForAsync("Goodbye");
        }

        // Authenticate on JSON port using the token
        using var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", host.JsonPort);
        using var reader = new StreamReader(tcp.GetStream(), Encoding.UTF8);
        using var writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

        var hello = await reader.ReadLineAsync();
        Assert.Contains("hello", hello);

        await writer.WriteLineAsync(JsonSerializer.Serialize(new { op = "token", token }));
        var gotState = false;
        for (var i = 0; i < 6; i++)
        {
            var line = await reader.ReadLineAsync();
            if (line != null && line.Contains("\"type\":\"state\"")) { gotState = true; break; }
        }
        Assert.True(gotState);
    }

    [Fact]
    public async Task Trusted_device_address_allows_passwordless_web_login_only_for_exact_socket_ip()
    {
        var map = ServerLaunchOptions.ParseTrustedAddresses("cc=100.100.217.10");
        Assert.True(LocalLogin.IsTrustedAddress(IPAddress.Parse("100.100.217.10"), "cc", map));
        Assert.True(LocalLogin.IsTrustedAddress(IPAddress.Parse("::ffff:100.100.217.10"), "CC", map));
        Assert.False(LocalLogin.IsTrustedAddress(IPAddress.Parse("100.100.217.11"), "cc", map));
        Assert.False(LocalLogin.IsTrustedAddress(IPAddress.Loopback, "cc", map));
        Assert.Equal("cc", LocalLogin.FindTrustedNameForAddress(IPAddress.Parse("100.100.217.10"), map));

        // 1) When 127.0.0.1 is NOT in TrustedAddresses, web op:"trusted" MUST fail (even with LocalTrusted=["cc"])
        int port1;
        using (var p = new TcpListener(IPAddress.Loopback, 0)) { p.Start(); port1 = ((IPEndPoint)p.LocalEndpoint).Port; }
        await using (var host1 = new GameServerHost(0, 0, NewDir("trust-deny"), seed: 403, launch: new ServerLaunchOptions
        {
            WebPort = port1, WebBind = "127.0.0.1", TrustLoopback = true,
            LocalTrusted = new List<string> { "cc" },
            TrustedAddresses = map
        }))
        {
            await host1.StartAsync();
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{host1.WebPort}/ws"), CancellationToken.None);
            var hello = await ReceiveWsTextAsync(ws);
            Assert.Contains("\"trustedName\":\"\"", hello);
            await SendWsJsonAsync(ws, new { op = "trusted" });
            var resp = await ReceiveWsTextAsync(ws);
            Assert.Contains("\"ok\":false", resp);
        }

        // 2) When 127.0.0.1 IS explicitly in TrustedAddresses["cc"], web op:"trusted" succeeds
        int port2;
        using (var p = new TcpListener(IPAddress.Loopback, 0)) { p.Start(); port2 = ((IPEndPoint)p.LocalEndpoint).Port; }
        await using (var host2 = new GameServerHost(0, 0, NewDir("trust-ok"), seed: 404, launch: new ServerLaunchOptions
        {
            WebPort = port2, WebBind = "127.0.0.1", TrustLoopback = false,
            TrustedAddresses = new Dictionary<string, List<string>> { ["cc"] = new List<string> { "127.0.0.1" } }
        }))
        {
            await host2.StartAsync();
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{host2.WebPort}/ws"), CancellationToken.None);
            var hello = await ReceiveWsTextAsync(ws);
            Assert.Contains("\"trustedName\":\"cc\"", hello);
            await SendWsJsonAsync(ws, new { op = "trusted" });
            var ok = false;
            for (var i = 0; i < 6; i++)
            {
                var msg = await ReceiveWsTextAsync(ws);
                if (msg.Contains("\"type\":\"auth\"") && msg.Contains("\"ok\":true") && msg.Contains("\"trusted\":true")) { ok = true; break; }
            }
            Assert.True(ok);
        }
    }
}
