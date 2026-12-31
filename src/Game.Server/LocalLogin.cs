using System.Net;
using System.Net.Sockets;

namespace Game.Server
{
    /// <summary>Loopback checks for passwordless trusted-local login.</summary>
    public static class LocalLogin
    {
        public static bool IsLoopback(IPAddress? address)
        {
            if (address == null)
            {
                return false;
            }

            if (IPAddress.IsLoopback(address))
            {
                return true;
            }

            if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv4MappedToIPv6)
            {
                return IPAddress.IsLoopback(address.MapToIPv4());
            }

            return false;
        }

        public static bool IsTrustedName(string? name, IEnumerable<string> trusted)
        {
            if (string.IsNullOrWhiteSpace(name) || trusted == null)
            {
                return false;
            }

            foreach (var item in trusted)
            {
                if (string.Equals(item, name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Passwordless login is allowed only for a raw telnet socket whose remote
        /// address is loopback. JSON, HTTP, and WebSocket never skip the password,
        /// even when the socket looks like 127.0.0.1, because a reverse proxy on
        /// the same machine would make every visitor look local.
        /// </summary>
        public static bool CanSkipPassword(IPAddress? remote, string? name, IEnumerable<string> trusted, bool trustLoopback, bool rawTelnet)
        {
            return trustLoopback && rawTelnet && IsLoopback(remote) && IsTrustedName(name, trusted);
        }

        public static bool IsTrustedAddress(IPAddress? remote, string name, IDictionary<string, List<string>>? trustedAddresses)
        {
            if (remote == null || string.IsNullOrWhiteSpace(name) || trustedAddresses == null || trustedAddresses.Count == 0)
            {
                return false;
            }

            var normalized = NormalizeIp(remote);
            foreach (var kv in trustedAddresses)
            {
                if (!string.Equals(kv.Key, name.Trim(), StringComparison.OrdinalIgnoreCase) || kv.Value == null)
                {
                    continue;
                }

                for (var i = 0; i < kv.Value.Count; i++)
                {
                    if (IPAddress.TryParse(kv.Value[i]?.Trim(), out var allowed) && NormalizeIp(allowed).Equals(normalized))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static string? FindTrustedNameForAddress(IPAddress? remote, IDictionary<string, List<string>>? trustedAddresses)
        {
            if (remote == null || trustedAddresses == null || trustedAddresses.Count == 0)
            {
                return null;
            }

            var normalized = NormalizeIp(remote);
            string? match = null;
            foreach (var kv in trustedAddresses)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                for (var i = 0; i < kv.Value.Count; i++)
                {
                    if (IPAddress.TryParse(kv.Value[i]?.Trim(), out var allowed) && NormalizeIp(allowed).Equals(normalized))
                    {
                        if (match != null && !string.Equals(match, kv.Key, StringComparison.OrdinalIgnoreCase))
                        {
                            return null; // ambiguous
                        }
                        match = kv.Key.Trim();
                    }
                }
            }

            return match;
        }

        private static IPAddress NormalizeIp(IPAddress ip)
        {
            return ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
        }
    }
}
