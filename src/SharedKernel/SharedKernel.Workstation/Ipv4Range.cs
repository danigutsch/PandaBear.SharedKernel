using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>An IPv4 address with the length of its network prefix.</summary>
/// <param name="Address">The address, as a number.</param>
/// <param name="Prefix">The length of the prefix, from 0 to 32.</param>
internal readonly record struct Ipv4Range(uint Address, int Prefix)
{
    /// <summary>Gets the first address of the network, as a number.</summary>
    public uint Network => First(Address, Prefix);

    /// <summary>Gets whether the whole network is in one of the private ranges of RFC 1918.</summary>
    public bool IsPrivate =>
        (Address >> 24 == 10 && Prefix >= 8) || (Address >> 20 == 0xAC1 && Prefix >= 12) || (Address >> 16 == 0xC0A8 && Prefix >= 16);

    /// <summary>Reads a canonical IPv4 address, with or without a prefix.</summary>
    /// <exception cref="InvalidOperationException">The text is something else.</exception>
    public static Ipv4Range Parse(string text) =>
        TryParse(text, out var range) ? range : throw new InvalidOperationException($"'{UntrustedText.Shown(text)}' is not an IPv4 address or range.");

    /// <summary>Reads a canonical IPv4 address, with or without a prefix.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out Ipv4Range range)
    {
        range = default;
        var parts = (text ?? string.Empty).Split('/');
        var prefix = 32;
        if (parts.Length > 2
            || !IPAddress.TryParse(parts[0], out var address)
            || address.AddressFamily != AddressFamily.InterNetwork
            || address.ToString() != parts[0]
            || (parts.Length == 2 && (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out prefix) || prefix > 32)))
        {
            return false;
        }

        range = new Ipv4Range(BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes()), prefix);
        return true;
    }

    /// <summary>Returns the text of an address.</summary>
    public static string Text(uint address)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, address);
        return new IPAddress(bytes).ToString();
    }

    /// <summary>Reports whether the two ranges have an address in common, which means that one contains the other.</summary>
    public bool Overlaps(Ipv4Range other)
    {
        var common = Math.Min(Prefix, other.Prefix);
        return First(Address, common) == First(other.Address, common);
    }

    // WHY: A shift by 32 does nothing in C#, so the empty prefix is a case of its own.
    private static uint First(uint address, int prefix) => prefix == 0 ? 0 : address & (uint.MaxValue << (32 - prefix));
}
