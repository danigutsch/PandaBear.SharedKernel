using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>The <c>links</c> section: the links a person is handed, and the DNS domain every hop of each must stay inside.</summary>
/// <param name="Domain">The lab domain; a link and every redirect hop must be a name inside it.</param>
/// <param name="MaxHops">The most redirects that are followed before the chain is a failure.</param>
/// <param name="Trust">The repository-relative PEM bundle of the declared certificate authorities, or <see langword="null"/> for the system store.</param>
/// <param name="Items">The links, each once.</param>
internal sealed record EndpointLinkSection(string Domain, int MaxHops, string? Trust, IReadOnlyList<EndpointLink> Items)
{
    /// <summary>Gets the address that each pinned <c>host:port</c> is connected to, whichever hop of whichever link asks for it.</summary>
    internal IReadOnlyDictionary<string, IPAddress> Pins => Items.Where(static link => link.Address is not null).DistinctBy(static link => EndpointLinkReader.Authority(link.Url))
        .ToDictionary(static link => EndpointLinkReader.Authority(link.Url), static link => link.Address!, StringComparer.OrdinalIgnoreCase);
}
