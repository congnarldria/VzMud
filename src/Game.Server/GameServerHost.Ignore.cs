using Game.Core;

namespace Game.Server
{
    public sealed partial class GameServerHost
    {
        private sealed class IgnoreNotice
        {
            public int Pending;
            public long? LastShown;
        }

        private const long IgnoreNoticeIntervalMs = 10000;
        private readonly object _ignoreSync = new object();
        private readonly Dictionary<string, IgnoreNotice> _ignoreNotices =
            new Dictionary<string, IgnoreNotice>(StringComparer.OrdinalIgnoreCase);

        private static string? IgnoreRecipient(ConnectedClient client)
        {
            return client.Stream != null ? client.Stream.Name : client.PlayerName;
        }

        private void FillIgnoreState(string name, PlayContext play)
        {
            lock (_state.Sync)
            {
                var p = _world.GetPlayer(name);
                if (p == null) return;
                play.IgnoredWords = (p.Character.IgnoredWords ?? new List<string>()).ToList();
                play.IgnoreQuiet = p.Character.IgnoreQuiet;
            }
        }

        private bool FilterText(string? recipient, string sender, string text, bool isTell = false)
        {
            if (string.IsNullOrEmpty(recipient)) return false;
            lock (_state.Sync)
            {
                var p = _world.GetPlayer(recipient);
                if (p == null) return false;
                var admin = !string.IsNullOrEmpty(sender) && _world.Admins.Contains(sender);
                return IgnoreFilter.ShouldDrop(p.Character, sender, text, isTell, admin);
            }
        }

        private bool FilterGameMessage(ConnectedClient client, GameMessage message)
        {
            if (!message.Filterable) return false;
            return FilterText(IgnoreRecipient(client), message.Sender, message.Text, message.IsTell);
        }

        private bool FilterChatRecord(string? recipient, ChatRecord record)
        {
            return FilterText(recipient, record.Sender, record.Text, record.Channel == "tell");
        }

        private bool FilterBridgeMessage(BridgeInboxMessage message, string player)
        {
            // Replies to the player's own ask command, and server/admin notices, remain visible.
            if (!string.IsNullOrWhiteSpace(message.ReplyTo)) return false;
            var from = (message.From ?? "").Trim();
            if (from.Equals("system", StringComparison.OrdinalIgnoreCase) ||
                from.Equals("server", StringComparison.OrdinalIgnoreCase) ||
                from.Equals("admin", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(from) && _world.Admins.Contains(from)))
                return false;
            return FilterText(player, from, message.Text ?? "");
        }

        private string? RecordIgnored(string? player)
        {
            if (string.IsNullOrEmpty(player)) return null;
            var p = _world.GetPlayer(player);
            if (p == null) return null;
            lock (_ignoreSync)
            {
                if (p.Character.IgnoreQuiet)
                {
                    if (_ignoreNotices.TryGetValue(player, out var quiet)) quiet.Pending = 0;
                    return null;
                }
                if (!_ignoreNotices.TryGetValue(player, out var notice))
                {
                    notice = new IgnoreNotice();
                    _ignoreNotices[player] = notice;
                }
                notice.Pending++;
                return TakeIgnoreNotice(player, p, notice, Environment.TickCount64);
            }
        }

        private static string? TakeIgnoreNotice(string player, PlayerState p, IgnoreNotice notice, long now)
        {
            if (p.Character.IgnoreQuiet)
            {
                notice.Pending = 0;
                return null;
            }
            if (notice.Pending <= 0) return null;
            if (notice.LastShown.HasValue && now - notice.LastShown.Value < IgnoreNoticeIntervalMs) return null;
            var count = notice.Pending;
            notice.Pending = 0;
            notice.LastShown = now;
            var zh = Loc.IsChinese(p.Character.Lang);
            var text = zh ? "(已過濾 " + count + " 則訊息)" :
                "(Filtered " + count + (count == 1 ? " message)" : " messages)");
            return ColorMarkup.Wrap("dim", text);
        }

        private async Task DropOrSendAsync(ConnectedClient client, string text, bool drop, CancellationToken ct)
        {
            if (!drop)
            {
                await SendToAsync(client, text, ct);
                return;
            }
            var notice = RecordIgnored(IgnoreRecipient(client));
            if (notice != null) await SendToAsync(client, notice, ct);
        }

        private async Task DeliverFilteredMessageAsync(string player, string text, bool drop, CancellationToken ct)
        {
            ConnectedClient? target;
            lock (_clientSync)
            {
                target = MessageRecipientsLocked().FirstOrDefault(c => string.Equals(c.PlayerName, player, StringComparison.OrdinalIgnoreCase));
            }
            if (target != null) await DropOrSendAsync(target, text, drop, ct);
        }

        private async Task FlushIgnoreNoticesAsync(CancellationToken ct)
        {
            List<KeyValuePair<string, string>> ready = new List<KeyValuePair<string, string>>();
            List<string> players;
            lock (_ignoreSync)
            {
                if (_ignoreNotices.Count == 0) return;
                players = _ignoreNotices.Keys.ToList();
            }
            var now = Environment.TickCount64;
            foreach (var player in players)
            {
                var p = _world.GetPlayer(player);
                lock (_ignoreSync)
                {
                    if (!_ignoreNotices.TryGetValue(player, out var notice)) continue;
                    if (p == null || !p.Online)
                    {
                        _ignoreNotices.Remove(player);
                        continue;
                    }
                    var text = TakeIgnoreNotice(player, p, notice, now);
                    if (text != null) ready.Add(new KeyValuePair<string, string>(player, text));
                    if (notice.Pending == 0 && (!notice.LastShown.HasValue || now - notice.LastShown.Value >= IgnoreNoticeIntervalMs))
                        _ignoreNotices.Remove(player);
                }
            }
            foreach (var item in ready)
                await SendToPlayerAsync(item.Key, item.Value, ct);
        }
    }
}
