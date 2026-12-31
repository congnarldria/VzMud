using System.Net.Sockets;
using System.Text;

namespace Game.Server
{
    /// <summary>
    /// 精簡 telnet：協商 UTF-8 友善的字元模式，剝除 IAC，並以位元組緩衝正確組出中文。
    /// </summary>
    public sealed class TelnetProtocol
    {
        public const byte Iac = 255;
        public const byte Dont = 254;
        public const byte Do = 253;
        public const byte Wont = 252;
        public const byte Will = 251;
        public const byte Sb = 250;
        public const byte Se = 240;
        public const byte Echo = 1;
        public const byte SuppressGoAhead = 3;
        public const byte Charset = 42;

        private readonly NetworkStream _stream;
        private readonly List<byte> _raw = new List<byte>();
        private readonly StringBuilder _line = new StringBuilder();
        private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
        private bool _iac;
        private byte _verb;
        private bool _sb;
        private readonly List<byte> _sbBuf = new List<byte>();
        public bool ClientUtf8 { get; private set; }
        private bool _skipLf;

        public TelnetProtocol(NetworkStream stream)
        {
            _stream = stream;
        }

        public async Task HandshakeAsync(CancellationToken ct)
        {
            // 伺服器負責回顯，並要求對方使用字元模式，避免客戶端一次送出整段造成中文被截斷的錯覺。
            await SendRawAsync(new byte[] { Iac, Will, Echo, Iac, Will, SuppressGoAhead, Iac, Do, SuppressGoAhead, Iac, Do, Charset }, ct);
        }

        public async Task WriteAsync(string text, CancellationToken ct)
        {
            var normalized = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            var bytes = Encoding.UTF8.GetBytes(normalized);
            await _stream.WriteAsync(bytes, ct);
            await _stream.FlushAsync(ct);
        }

        private readonly Queue<byte> _pending = new Queue<byte>();

        public async Task<string?> ReadLineAsync(bool echo, CancellationToken ct)
        {
            var buf = new byte[256];
            while (true)
            {
                while (_pending.Count > 0)
                {
                    var queued = _pending.Dequeue();
                    var ready = await ConsumeAsync(queued, echo, ct);
                    if (ready != null)
                    {
                        return ready;
                    }
                }

                var n = await _stream.ReadAsync(buf, ct);
                if (n <= 0)
                {
                    return null;
                }

                for (var i = 0; i < n; i++)
                {
                    _pending.Enqueue(buf[i]);
                }
            }
        }

        private async Task<string?> ConsumeAsync(byte b, bool echo, CancellationToken ct)
        {
            if (_sb)
            {
                if (_iac)
                {
                    _iac = false;
                    if (b == Se)
                    {
                        HandleSubnegotiation();
                        _sb = false;
                        _sbBuf.Clear();
                    }
                    else if (b == Iac)
                    {
                        _sbBuf.Add(Iac);
                    }

                    return null;
                }

                if (b == Iac)
                {
                    _iac = true;
                    return null;
                }

                _sbBuf.Add(b);
                return null;
            }

            if (_iac)
            {
                if (_verb == 0)
                {
                    if (b == Iac)
                    {
                        _iac = false;
                        return await PushDataAsync(Iac, echo, ct);
                    }

                    if (b == Sb)
                    {
                        _verb = Sb;
                        return null;
                    }

                    if (b == Will || b == Wont || b == Do || b == Dont)
                    {
                        _verb = b;
                        return null;
                    }

                    _iac = false;
                    return null;
                }

                if (_verb == Sb)
                {
                    _sb = true;
                    _iac = false;
                    _verb = 0;
                    _sbBuf.Clear();
                    _sbBuf.Add(b); // option code
                    return null;
                }

                await HandleOptionAsync(_verb, b, ct);
                _iac = false;
                _verb = 0;
                return null;
            }

            if (b == Iac)
            {
                _iac = true;
                _verb = 0;
                return null;
            }

            return await PushDataAsync(b, echo, ct);
        }

        private async Task HandleOptionAsync(byte verb, byte option, CancellationToken ct)
        {
            if (verb == Do && option == Charset)
            {
                // CHARSET REQUEST UTF-8
                var payload = new List<byte> { Iac, Sb, Charset, 1 };
                payload.AddRange(Encoding.ASCII.GetBytes("UTF-8"));
                payload.Add(Iac);
                payload.Add(Se);
                await SendRawAsync(payload.ToArray(), ct);
            }
            else if (verb == Will && option == Charset)
            {
                ClientUtf8 = true;
            }
        }

        private void HandleSubnegotiation()
        {
            if (_sbBuf.Count >= 2 && _sbBuf[0] == Charset)
            {
                ClientUtf8 = true;
            }
        }

        private async Task<string?> PushDataAsync(byte b, bool echo, CancellationToken ct)
        {
            if (b == 0)
            {
                return null;
            }

            if (b == (byte)'\n' && _skipLf)
            {
                _skipLf = false;
                return null;
            }

            if (b == (byte)'\r' || b == (byte)'\n')
            {
                _skipLf = b == (byte)'\r';
                var text = FlushChars();
                if (echo)
                {
                    await WriteAsync("\r\n", ct);
                }

                _raw.Clear();
                _line.Clear();
                _decoder.Reset();
                return text;
            }

            _skipLf = false;

            if (b == 8 || b == 127)
            {
                if (_line.Length > 0)
                {
                    _line.Length--;
                    if (echo)
                    {
                        await WriteAsync("\b \b", ct);
                    }
                }

                _raw.Clear();
                return null;
            }

            _raw.Add(b);
            FlushAvailableChars();
            if (echo)
            {
                await _stream.WriteAsync(new[] { b }, ct);
            }

            return null;
        }

        private void FlushAvailableChars()
        {
            if (_raw.Count == 0)
            {
                return;
            }

            var bytes = _raw.ToArray();
            var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
            _decoder.Convert(bytes, 0, bytes.Length, chars, 0, chars.Length, false, out var usedBytes, out var usedChars, out _);
            if (usedChars > 0)
            {
                _line.Append(chars, 0, usedChars);
            }

            if (usedBytes > 0)
            {
                _raw.RemoveRange(0, usedBytes);
            }
        }

        private string FlushChars()
        {
            FlushAvailableChars();
            if (_raw.Count > 0)
            {
                // 殘缺序列以替代字元結束，避免半個中文字卡住下一行
                _line.Append('\uFFFD');
                _raw.Clear();
            }

            return _line.ToString().TrimEnd('\r', '\n');
        }

        private Task SendRawAsync(byte[] data, CancellationToken ct)
        {
            return _stream.WriteAsync(data, ct).AsTask();
        }
    }
}
