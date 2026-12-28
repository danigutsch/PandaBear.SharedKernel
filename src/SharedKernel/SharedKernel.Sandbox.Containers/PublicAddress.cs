using System.Net;

namespace SharedKernel.Sandbox.Containers;

/// <summary>Tells addresses of the public internet from those of this machine and of private networks.</summary>
public static class PublicAddress
{
    private static readonly (IPAddress Network, int Bits)[] NotPublic =
    [
        (IPAddress.Parse("0.0.0.0"), 8), (IPAddress.Parse("10.0.0.0"), 8), (IPAddress.Parse("100.64.0.0"), 10), (IPAddress.Parse("127.0.0.0"), 8),
        (IPAddress.Parse("169.254.0.0"), 16), (IPAddress.Parse("172.16.0.0"), 12), (IPAddress.Parse("192.0.0.0"), 24), (IPAddress.Parse("192.0.2.0"), 24),
        (IPAddress.Parse("192.168.0.0"), 16), (IPAddress.Parse("198.18.0.0"), 15), (IPAddress.Parse("198.51.100.0"), 24), (IPAddress.Parse("203.0.113.0"), 24),
        (IPAddress.Parse("224.0.0.0"), 4), (IPAddress.Parse("240.0.0.0"), 4),
        (IPAddress.Parse("::"), 127), (IPAddress.Parse("64:ff9b::"), 96), (IPAddress.Parse("2001:db8::"), 32), (IPAddress.Parse("fc00::"), 7),
        (IPAddress.Parse("fe80::"), 10), (IPAddress.Parse("fec0::"), 10), (IPAddress.Parse("ff00::"), 8),
    ];

    /// <summary>Returns whether an address belongs to the public internet. An IPv4 address inside an IPv6 one counts as the IPv4 address.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> for a public address, and <see langword="false"/> for one of this machine, of a private network or of a reserved range.</returns>
    /// <exception cref="ArgumentNullException">The argument is <see langword="null"/>.</exception>
    public static bool Is(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        var bytes = plain.GetAddressBytes();
        return !NotPublic.Any(range => range.Network.AddressFamily == plain.AddressFamily && StartsWith(bytes, range.Network.GetAddressBytes(), range.Bits));
    }

    private static bool StartsWith(byte[] address, byte[] network, int bits)
    {
        for (var index = 0; index < address.Length && bits > 0; index++, bits -= 8)
        {
            var mask = bits >= 8 ? 0xFF : 0xFF << (8 - bits) & 0xFF;
            if ((address[index] & mask) != (network[index] & mask))
            {
                return false;
            }
        }

        return true;
    }
}
