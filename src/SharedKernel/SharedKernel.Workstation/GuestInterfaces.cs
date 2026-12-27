using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>Reads the addresses of the network interfaces of the host.</summary>
internal static class GuestInterfaces
{
    /// <summary>Returns the IPv4 addresses of an interface with their prefixes. A missing interface has none.</summary>
    public static IReadOnlyList<string> Addresses(string name) =>
    [
        .. NetworkInterface.GetAllNetworkInterfaces()
            .Where(candidate => candidate.Name == name)
            .SelectMany(static candidate => candidate.GetIPProperties().UnicastAddresses)
            .Where(static unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(static unicast => string.Create(CultureInfo.InvariantCulture, $"{unicast.Address}/{unicast.PrefixLength}")),
    ];
}
