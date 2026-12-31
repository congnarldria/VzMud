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

        await a.SendAsync("邀請 測試乙");
        await b.WaitForAsync("invited");
        await b.SendAsync("接受");
        await a.WaitForAsync("joined");

        await a.SendAsync("進入地城");
        await a.WaitForAsync("dark dungeon");
        await a.SendAsync("東");
        await a.WaitForAsync("(2,1)");
        await a.SendAsync("東");
        var room = await a.WaitForAsync("Goblin");
        Assert.DoesNotContain("Combat begins", room);
        await a.SendAsync("kill g");
        var battleText = await a.WaitForAsync("[Combat]");
        Assert.Contains("[Combat]", battleText);

        await a.SendAsync("自動");
        await b.SendAsync("自動");
        var victory = await a.WaitForAsync("Victory", TimeSpan.FromSeconds(25));
        Assert.Contains("Loot", victory);

        await a.SendAsync("手動");
        await b.SendAsync("手動");
        await a.SendAsync("撿起");
        await a.SendAsync("狀態");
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
            var town = await first.WaitForAsync("map only works in the dungeon");
            Assert.Contains("Town has no dungeon minimap", town);
            await first.SendAsync("enter");
            await first.WaitForAsync("dark dungeon");
            await first.SendAsync("m");
            var dungeon = await first.WaitForAsync("[Minimap]");
            Assert.Contains("[Minimap]", dungeon);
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

    private sealed class TelnetTestClient : IDisposable
    {
        private TcpClient? _tcp;
        private NetworkStream? _stream;
        private readonly byte[] _buf = new byte[1024];
        private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
        private readonly StringBuilder _all = new StringBuilder();
        private readonly Queue<byte> _pending = new Queue<byte>();
        private bool _iac;
        private int _iacNeed;

        public async Task ConnectAsync(string host, int port)
        {
            _tcp = new TcpClient();
            await _tcp.ConnectAsync(host, port);
            _stream = _tcp.GetStream();
        }

        public async Task LoginAsync(string name, string password)
        {
            await WaitForAsync("Character name");
            await SendAsync(name);
            await WaitForAsync("Password");
            await SendAsync(password);
            await WaitForAsync("Welcome back");
        }

        public async Task SendAsync(string line)
        {
            var bytes = Encoding.UTF8.GetBytes(line + "\r\n");
            await _stream!.WriteAsync(bytes);
            await _stream.FlushAsync();
        }

        private Task<int>? _readTask;

        public async Task<string> WaitForAsync(string token, TimeSpan? timeout = null)
        {
            var limit = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(8));
            while (DateTime.UtcNow < limit)
            {
                if (_all.ToString().Contains(token))
                {
                    return _all.ToString();
                }

                _readTask ??= _stream!.ReadAsync(_buf).AsTask();
                var done = await Task.WhenAny(_readTask, Task.Delay(200));
                if (done != _readTask)
                {
                    continue;
                }

                var n = await _readTask;
                _readTask = null;
                if (n <= 0) break;
                AppendDecoded(_buf, n);
            }

            throw new TimeoutException("Timed out waiting for \"" + token + "\". Output so far:\n" + _all);
        }

        private void AppendDecoded(byte[] buf, int n)
        {
            for (var i = 0; i < n; i++)
            {
                var b = buf[i];
                if (_iac)
                {
                    if (_iacNeed > 0)
                    {
                        _iacNeed--;
                        if (_iacNeed == 0) _iac = false;
                        continue;
                    }

                    if (b == 251 || b == 252 || b == 253 || b == 254)
                    {
                        _iacNeed = 1;
                        continue;
                    }

                    _iac = false;
                    continue;
                }

                if (b == 255)
                {
                    _iac = true;
                    _iacNeed = 0;
                    continue;
                }

                _pending.Enqueue(b);
            }

            if (_pending.Count == 0) return;
            var bytes = _pending.ToArray();
            var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            _decoder.Convert(bytes, 0, bytes.Length, chars, 0, chars.Length, false, out var usedBytes, out var usedChars, out _);
            if (usedChars > 0)
            {
                _all.Append(chars, 0, usedChars);
            }

            _pending.Clear();
            for (var i = usedBytes; i < bytes.Length; i++)
            {
                _pending.Enqueue(bytes[i]);
            }
        }

        public void Dispose()
        {
            _stream?.Dispose();
            _tcp?.Dispose();
        }
    }
}
