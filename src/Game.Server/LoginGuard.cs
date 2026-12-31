using System.Collections.Concurrent;
using System.Net;

namespace Game.Server
{
    /// <summary>Per-IP and per-account login failure tracking with temporary lockout.</summary>
    public sealed class LoginGuard
    {
        private readonly ConcurrentDictionary<string, Attempt> _ips = new ConcurrentDictionary<string, Attempt>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Attempt> _accounts = new ConcurrentDictionary<string, Attempt>(StringComparer.OrdinalIgnoreCase);
        private readonly int _maxFailures;
        private readonly TimeSpan _baseLock;
        private readonly TimeSpan _maxLock;
        private readonly Action<string> _log;

        public LoginGuard(int maxFailures, TimeSpan baseLock, TimeSpan maxLock, Action<string>? log = null)
        {
            _maxFailures = Math.Max(1, maxFailures);
            _baseLock = baseLock <= TimeSpan.Zero ? TimeSpan.FromSeconds(30) : baseLock;
            _maxLock = maxLock < _baseLock ? _baseLock : maxLock;
            _log = log ?? Console.WriteLine;
        }

        public bool IsBlocked(IPAddress? remote, string? account, out TimeSpan retryAfter)
        {
            retryAfter = TimeSpan.Zero;
            var now = DateTime.UtcNow;
            var ipWait = Remaining(_ips, Key(remote), now);
            var accountWait = Remaining(_accounts, AccountKey(account), now);
            retryAfter = ipWait > accountWait ? ipWait : accountWait;
            return retryAfter > TimeSpan.Zero;
        }

        public void Fail(IPAddress? remote, string? account)
        {
            var now = DateTime.UtcNow;
            Note(_ips, Key(remote), now, "ip");
            if (!string.IsNullOrWhiteSpace(account))
            {
                Note(_accounts, AccountKey(account), now, "account");
            }
        }

        public void Success(IPAddress? remote, string? account)
        {
            _ips.TryRemove(Key(remote), out _);
            if (!string.IsNullOrWhiteSpace(account))
            {
                _accounts.TryRemove(AccountKey(account), out _);
            }
        }

        private void Note(ConcurrentDictionary<string, Attempt> map, string key, DateTime now, string kind)
        {
            var attempt = map.AddOrUpdate(key, _ => new Attempt { Failures = 1 }, (_, old) =>
            {
                if (old.LockedUntil > now)
                {
                    return old;
                }

                old.Failures++;
                return old;
            });

            if (attempt.Failures < _maxFailures || attempt.LockedUntil > now)
            {
                return;
            }

            var steps = Math.Max(0, attempt.Failures - _maxFailures);
            var seconds = _baseLock.TotalSeconds * Math.Pow(2, Math.Min(steps, 8));
            var lockFor = TimeSpan.FromSeconds(Math.Min(seconds, _maxLock.TotalSeconds));
            attempt.LockedUntil = now + lockFor;
            _log("Login lockout: " + kind + " " + key + " after " + attempt.Failures + " failures, retry in " + (int)lockFor.TotalSeconds + "s.");
        }

        private static TimeSpan Remaining(ConcurrentDictionary<string, Attempt> map, string key, DateTime now)
        {
            if (!map.TryGetValue(key, out var attempt) || attempt.LockedUntil <= now)
            {
                return TimeSpan.Zero;
            }

            return attempt.LockedUntil - now;
        }

        private static string Key(IPAddress? remote)
        {
            return remote == null ? "unknown" : remote.ToString();
        }

        private static string AccountKey(string? account)
        {
            return (account ?? "").Trim().ToLowerInvariant();
        }

        private sealed class Attempt
        {
            public int Failures;
            public DateTime LockedUntil;
        }
    }

    /// <summary>Caps simultaneous connections from one remote address.</summary>
    public sealed class ConnectionGate
    {
        private readonly ConcurrentDictionary<string, int> _counts = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly int _maxPerIp;

        public ConnectionGate(int maxPerIp)
        {
            _maxPerIp = Math.Max(1, maxPerIp);
        }

        public bool TryEnter(IPAddress? remote)
        {
            var key = remote == null ? "unknown" : remote.ToString();
            while (true)
            {
                var current = _counts.GetOrAdd(key, 0);
                if (current >= _maxPerIp)
                {
                    return false;
                }

                if (_counts.TryUpdate(key, current + 1, current))
                {
                    return true;
                }
            }
        }

        public void Leave(IPAddress? remote)
        {
            var key = remote == null ? "unknown" : remote.ToString();
            while (true)
            {
                if (!_counts.TryGetValue(key, out var current))
                {
                    return;
                }

                if (current <= 1)
                {
                    _counts.TryRemove(key, out _);
                    return;
                }

                if (_counts.TryUpdate(key, current - 1, current))
                {
                    return;
                }
            }
        }
    }

    /// <summary>Parses bind addresses. Empty, *, and 0.0.0.0 mean all IPv4 interfaces.</summary>
    public static class BindAddress
    {
        public static IPAddress Parse(string? text)
        {
            var value = (text ?? "").Trim();
            if (value.Length == 0 || value == "*" || value == "0.0.0.0")
            {
                return IPAddress.Any;
            }

            if (value == "::" || value == "[::]")
            {
                return IPAddress.IPv6Any;
            }

            if (string.Equals(value, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return IPAddress.Loopback;
            }

            return IPAddress.Parse(value);
        }
    }
}
