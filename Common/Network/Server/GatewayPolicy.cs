using System.Net;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

internal static class GatewayPolicy
{
    /// <summary>True for 127.0.0.0/8 and ::1, also when they arrive as IPv4-mapped IPv6 (::ffff:127.0.0.1).</summary>
    public static bool IsLoopback(IPAddress address)
    {
        if (address == null) return false;

        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        return IPAddress.IsLoopback(address);
    }

    /// <summary>
    ///     True if both addresses are the same, or both are this machine. IPv4 and its IPv4-mapped IPv6 form count as
    ///     the same; an unknown address is nobody's.
    /// </summary>
    public static bool SameMachine(IPAddress first, IPAddress second)
    {
        if (first == null || second == null) return false;

        if (first.IsIPv4MappedToIPv6) first = first.MapToIPv4();
        if (second.IsIPv4MappedToIPv6) second = second.MapToIPv4();

        return first.Equals(second) || (IPAddress.IsLoopback(first) && IPAddress.IsLoopback(second));
    }
}
