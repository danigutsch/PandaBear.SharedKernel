using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decides which listening sockets another machine can reach, and which sit on a globally routable IPv6 address.</summary>
/// <param name="tailnet">The ranges that are reachable, but not from the segment.</param>
internal sealed class ListenerClassifier(IReadOnlyList<IPNetwork> tailnet)
{
    private static readonly HashSet<string> Wildcards = new(["0.0.0.0", "::", "*"], StringComparer.Ordinal);

    /// <summary>
    /// Returns whether a host on the segment could open the socket. Loopback is reachable from nowhere, and a tailnet address is reachable but not from
    /// the segment. An address shape that nobody recognises fails closed.
    /// </summary>
    internal bool ReachableFromSegment(ListenerSocket socket)
        => Wildcards.Contains(socket.Address) || !IPAddress.TryParse(socket.Address, out var ip) || !(IPAddress.IsLoopback(ip) || tailnet.Any(network => network.Contains(ip)));

    /// <summary>
    /// Returns whether the socket is on <c>::</c> or a global IPv6 address. <c>[::]</c> is not the v6 twin of <c>0.0.0.0</c>: v6 is usually not translated,
    /// so a v6 wildcard is reachable from the internet unless a firewall says otherwise, which is a different and worse finding than a segment exposure.
    /// </summary>
    internal static bool GloballyRoutable(ListenerSocket socket)
        => socket.Address == "::" || (IPAddress.TryParse(socket.Address, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 && IsGlobal(ip));

    private static bool IsGlobal(IPAddress ip)
    {
        var bytes = ip.GetAddressBytes();
        var documentation = bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8;
        return !(IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal || ip.IsIPv4MappedToIPv6 || documentation);
    }
}
