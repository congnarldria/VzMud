using System.Net.Sockets;
using System.Text;

namespace Game.Tests;

internal sealed class TelnetTestClient : IDisposable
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
        await WaitForAsync("Password:");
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
