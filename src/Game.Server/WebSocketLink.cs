using System.Net.WebSockets;
using System.Text;

namespace Game.Server
{
    /// <summary>Serializes text frames on one browser socket.</summary>
    public sealed class WebSocketLink
    {
        private sealed class Outgoing
        {
            public string Text = "";
            public TaskCompletionSource<bool> Completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private readonly WebSocket _socket;
        private readonly object _sync = new object();
        private readonly Queue<Outgoing> _queue = new Queue<Outgoing>();
        private readonly int _maxBytes;
        private bool _pumping;
        private bool _stopped;
        private long _queuedBytes;

        public WebSocketLink(WebSocket socket, int maxBytes)
        {
            _socket = socket;
            _maxBytes = Math.Max(1024, maxBytes);
        }

        public WebSocket Socket => _socket;

        public async Task SendAsync(string text, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            await Enqueue(text).WaitAsync(ct);
        }

        /// <summary>Queue a frame without waiting, preserving the order in which frames were recorded.</summary>
        public void Queue(string text)
        {
            _ = Enqueue(text).ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private Task Enqueue(string text)
        {
            var item = new Outgoing { Text = text ?? "" };
            var overflow = false;
            lock (_sync)
            {
                if (_stopped) return Task.CompletedTask;
                _queue.Enqueue(item);
                _queuedBytes += item.Text.Length * 2L;
                overflow = _queuedBytes > 4 * 1024 * 1024;
                if (!_pumping)
                {
                    _pumping = true;
                    _ = Task.Run(PumpAsync);
                }
            }
            if (overflow) Abort();
            return item.Completion.Task;
        }

        private async Task PumpAsync()
        {
            while (true)
            {
                Outgoing item;
                lock (_sync)
                {
                    if (_stopped || _queue.Count == 0)
                    {
                        _pumping = false;
                        return;
                    }
                    item = _queue.Dequeue();
                    _queuedBytes -= item.Text.Length * 2L;
                }

                try
                {
                    if (_socket.State == WebSocketState.Open)
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        await _socket.SendAsync(Encoding.UTF8.GetBytes(item.Text), WebSocketMessageType.Text, true, timeout.Token);
                    }
                    item.Completion.TrySetResult(true);
                }
                catch (Exception)
                {
                    item.Completion.TrySetResult(true);
                    Abort();
                }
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

        public void Abort()
        {
            try { _socket.Abort(); } catch (Exception) { }
            FailPending();
        }

        private void FailPending()
        {
            lock (_sync)
            {
                _stopped = true;
                while (_queue.Count > 0)
                {
                    _queue.Dequeue().Completion.TrySetResult(true);
                }
                _queuedBytes = 0;
            }
        }

        /// <summary>Tell a replaced client why it is closing, without letting a half-open socket delay the new session.</summary>
        public void Retire(string notice)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await SendAsync(notice, timeout.Token);
                    if (_socket.State == WebSocketState.Open)
                    {
                        await _socket.CloseOutputAsync((WebSocketCloseStatus)4001, "replaced", timeout.Token);
                        await Task.Delay(100, timeout.Token);
                    }
                }
                catch (Exception)
                {
                }
                finally
                {
                    Abort();
                }
            });
        }

        public async Task CloseAsync()
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                while (true)
                {
                    lock (_sync)
                    {
                        if (!_pumping) break;
                    }
                    if (timeout.IsCancellationRequested) break;
                    await Task.Delay(10);
                }
                if (_socket.State == WebSocketState.Open || _socket.State == WebSocketState.CloseReceived)
                {
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token);
                }
            }
            catch (Exception)
            {
            }
            finally
            {
                FailPending();
            }
        }
    }
}
