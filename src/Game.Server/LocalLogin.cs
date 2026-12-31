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
    }
}
