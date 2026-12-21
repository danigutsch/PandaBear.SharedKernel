using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decides whether a host is a DNS name inside the lab domain. A wildcard certificate never covers an address, so a link that ends on one greets a person with a warning.</summary>
internal static class EndpointLinkHost
{
    /// <summary>Returns why the URL's host is not a DNS name inside <paramref name="domain"/>, or <see langword="null"/> when it is.</summary>
    /// <param name="url">The URL.</param>
    /// <param name="domain">The lab domain.</param>
    public static string? Outside(Uri url, string domain)
    {
        var host = url.IdnHost.Trim('[', ']');
        if (url.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 || IPAddress.TryParse(host, out _))
        {
            return $"the raw IP {host}: the wildcard certificate never covers an address, so the browser flags it";
        }

        // WHY: This is also where a zero-padded literal such as 192.168.001.34 lands: a browser still resolves it as an address, so it is "not a name inside the domain".
        return host.Equals(domain, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase) ? null : $"{host}, which is outside {domain}";
    }
}
