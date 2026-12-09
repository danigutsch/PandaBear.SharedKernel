using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Site-supplied origins, native addresses and TSIG key name. Credentials are opened separately.</summary>
/// <param name="PrimaryOrigin">Primary administration origin.</param>
/// <param name="SecondaryOrigin">Secondary administration origin.</param>
/// <param name="PrimaryAddress">Authoritative primary and AXFR source address.</param>
/// <param name="SecondaryAddress">Authoritative secondary and NOTIFY destination.</param>
/// <param name="KeyName">Site-owned TSIG key name.</param>
/// <param name="PrimaryUser">Primary administrator name.</param>
/// <param name="SecondaryUser">Secondary administrator name.</param>
internal sealed record DnsTransferPair(string PrimaryOrigin, string SecondaryOrigin, string PrimaryAddress, string SecondaryAddress,
    string KeyName, string PrimaryUser, string SecondaryUser)
{
    /// <summary>Requires distinct administration origins and standard-port unicast transfers between distinct hosts.</summary>
    internal bool IsValid()
        => DnsRecordOperator.Origin(PrimaryOrigin) is { } primary && DnsRecordOperator.Origin(SecondaryOrigin) is { } secondary && !SameOrigin(primary, secondary)
            && Address(PrimaryAddress) is { } left && Address(SecondaryAddress) is { } right && !left.Equals(right)
            && !string.IsNullOrWhiteSpace(PrimaryUser) && !string.IsNullOrWhiteSpace(SecondaryUser) && KeyName.Length is > 0 and <= 253
            && KeyName.Split('.').All(label => label.Length is > 0 and <= 63 && label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));

    private static bool SameOrigin(Uri left, Uri right)
        => left.Scheme == right.Scheme && left.Port == right.Port && string.Equals(OriginHost(left), OriginHost(right), StringComparison.OrdinalIgnoreCase);

    private static string OriginHost(Uri uri)
        => IPAddress.TryParse(uri.IdnHost, out var address) ? Normalize(address).ToString() : uri.IdnHost.TrimEnd('.');

    private static IPAddress? Address(string value)
    {
        if (!IPAddress.TryParse(value, out var parsed) || !parsed.ToString().Equals(value, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var address = Normalize(parsed);
        return !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any) && !address.Equals(IPAddress.Broadcast)
            && !address.IsIPv6Multicast && (address.AddressFamily != AddressFamily.InterNetwork || address.GetAddressBytes()[0] is < 224 or > 239) ? address : null;
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
