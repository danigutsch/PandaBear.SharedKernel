using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The addresses of the host and the guest on the bridge.</summary>
/// <param name="HostAddress">The address of the host.</param>
/// <param name="GuestAddress">The address of the guest.</param>
/// <param name="Range">The range of the bridge, such as <c>172.30.5.0/24</c>.</param>
internal sealed record GuestNetwork(string HostAddress, string GuestAddress, string Range)
{
    private const uint LastNumber = 0xFF;

    /// <summary>Derives the addresses from the one of the bridge. The guest gets the declared host number in the /24 of the host.</summary>
    /// <param name="bridgeAddress">The address of the bridge, such as <c>172.30.5.1/24</c>.</param>
    /// <param name="guestHostNumber">The last number of the address of the guest.</param>
    /// <exception cref="InvalidOperationException">The bridge cannot hold the guest.</exception>
    public static GuestNetwork Parse(string bridgeAddress, int guestHostNumber)
    {
        var host = Ipv4Range.Parse(bridgeAddress);
        var guest = (host.Address & ~LastNumber) | (uint)guestHostNumber;
        return host.Prefix <= 24 && guest != host.Address
            ? new GuestNetwork(
                Ipv4Range.Text(host.Address),
                Ipv4Range.Text(guest),
                string.Create(CultureInfo.InvariantCulture, $"{Ipv4Range.Text(host.Network)}/{host.Prefix}"))
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The bridge address '{UntrustedText.Shown(bridgeAddress)}' must be an IPv4 /24 or wider whose last number is not {guestHostNumber}, which the guest gets."));
    }

    /// <summary>
    /// Reports whether a bridge can be declared at an address: canonical text, exactly a /24, in a private range of RFC 1918, and neither the
    /// network, the broadcast address, nor the guest.
    /// </summary>
    public static bool IsDeclarable(string address, int guestHostNumber) =>
        address.EndsWith("/24", StringComparison.Ordinal)
        && Ipv4Range.TryParse(address, out var range)
        && (range.Address >> 24 == 10 || range.Address >> 20 == 0xAC1 || range.Address >> 16 == 0xC0A8)
        && (range.Address & LastNumber) is not (0 or LastNumber)
        && (range.Address & LastNumber) != (uint)guestHostNumber;
}
