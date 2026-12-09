using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Normalises and compares the IPv4 and hardware addresses of a DHCP declaration and of the server's answers.</summary>
internal static class DhcpAddress
{
    /// <summary>Returns the canonical dotted form of an IPv4 address.</summary>
    /// <exception cref="FormatException">The value is not a dotted-quad IPv4 address.</exception>
    internal static string Ip(string value)
        => value.Count(c => c == '.') == 3 && IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork
            ? address.ToString() : throw new FormatException("Invalid IPv4 address.");

    /// <summary>Returns the uppercase colon-separated form of a hardware address; the server answers dashes and accepts colons.</summary>
    /// <exception cref="FormatException">The value is not six two-digit hexadecimal groups.</exception>
    internal static string Mac(string value)
    {
        var parts = value.Trim().Replace('-', ':').ToUpperInvariant().Split(':');
        return parts.Length == 6 && parts.All(part => part.Length == 2 && part.All(char.IsAsciiHexDigit)) ? string.Join(':', parts) : throw new FormatException("Invalid hardware address.");
    }

    /// <summary>Reports whether the locally-administered bit is set, which marks an address a device made up and rotates.</summary>
    internal static bool Randomised(string mac) => (Convert.ToInt32(mac[..2], 16) & 0x02) != 0;

    /// <summary>Reports whether an address lies inside the inclusive dynamic range.</summary>
    internal static bool InRange(string address, string first, string last)
        => Number(address) >= Number(first) && Number(address) <= Number(last);

    /// <summary>Returns the address as a number for ordering.</summary>
    internal static uint Number(string address)
    {
        var bytes = IPAddress.Parse(address).GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }
}
