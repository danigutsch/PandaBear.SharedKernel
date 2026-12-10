using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>Opens the transport of a recovery check: direct, never redirected or proxied, and connected to the declared address of the origin without asking DNS.</summary>
internal static class RecoveryTransport
{
    /// <summary>Creates the handler.</summary>
    /// <param name="origin">The declared origin; its name stays the TLS name and the <c>Host</c> header.</param>
    /// <param name="address">The address to connect to, or <see langword="null"/> to resolve the name.</param>
    internal static HttpMessageHandler Open(Uri origin, IPAddress? address)
    {
        if (address is null)
        {
            return DnsRecordOperator.Transport();
        }

        using var trust = EndpointTrust.Open(null);
        return EndpointLinkTransport.Open(trust, declared: false, new Dictionary<string, IPAddress>(StringComparer.Ordinal) { [$"{origin.Host}:{origin.Port}"] = address });
    }
}
