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

        public static bool CanSkipPassword(IPAddress? remote, string? name, IEnumerable<string> trusted)
        {
            return IsLoopback(remote) && IsTrustedName(name, trusted);
        }
    }
}
