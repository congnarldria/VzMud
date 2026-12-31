using System.Net.WebSockets;
using System.Text;

namespace Game.Server
{
    /// <summary>Serializes text frames on one browser socket.</summary>
    public sealed class WebSocketLink
    {
        private readonly WebSocket _socket;
        private readonly SemaphoreSlim _send = new SemaphoreSlim(1, 1);
        private readonly int _maxBytes;

        public WebSocketLink(WebSocket socket, int maxBytes)
        {
            _socket = socket;
            _maxBytes = Math.Max(1024, maxBytes);
        }

        public WebSocket Socket => _socket;

        public async Task SendAsync(string text, CancellationToken ct)
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? "");
            await _send.WaitAsync(ct);
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
                }
            }
            finally
            {
                _send.Release();
            }
        }

        public async Task<string?> ReceiveAsync(CancellationToken ct)
        {
            var buffer = new byte[4096];
            using var ms = new MemoryStream();
            while (true)
            {
                var result = await _socket.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return null;
                }

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    continue;
                }

                ms.Write(buffer, 0, result.Count);
                if (ms.Length > _maxBytes)
                {
                    throw new InvalidOperationException("message too large");
                }

                if (result.EndOfMessage)
                {
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
        }

        public async Task CloseAsync()
        {
            try
            {
                if (_socket.State == WebSocketState.Open || _socket.State == WebSocketState.CloseReceived)
                {
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
