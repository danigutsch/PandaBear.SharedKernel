using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>links</c> section of an endpoint declaration.</summary>
internal static class EndpointLinkReader
{
    private const int DefaultMaximumHops = 12;

    /// <summary>Reads and validates the section, and removes a link that only differs by a trailing slash from an earlier one.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid value.</exception>
    internal static EndpointLinkSection Read(YamlValue node)
    {
        var fields = Fields(node, ["domain", "items"], ["maxHops", "trust"]);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = Items(fields["items"]).Select(Link).Where(link => seen.Add(Normalise(link.Url))).OrderBy(static link => link.Label, StringComparer.Ordinal).ThenBy(static link => link.Url.AbsoluteUri, StringComparer.Ordinal).ToArray();
        var hops = fields.TryGetValue("maxHops", out var value) ? Count(value, 100) : DefaultMaximumHops;
        return items.Length == 0 || hops == 0 ? throw new FormatException("links must list at least one link, and maxHops must be from 1 to 100.")
            : new(Host(fields["domain"]), hops, Optional(fields, "trust", FileReference), items);
    }

    /// <summary>Gets the one spelling of a destination: the same GET is not made twice for <c>/x</c> and <c>/x/</c>.</summary>
    internal static string Normalise(Uri url) => url.AbsoluteUri.TrimEnd('/');

    private static EndpointLink Link(YamlValue node)
    {
        var fields = Fields(node, ["url"], ["label", "status", "redirectTo", "marker"]);
        var url = Url(fields["url"]);
        var status = fields.TryGetValue("status", out var code) ? Count(code, 599) : (int?)null;
        return new(fields.TryGetValue("label", out var label) ? Text(label) : url.AbsoluteUri, url, status is < 100 ? throw new FormatException("A link status must be an HTTP status.") : status,
            fields.TryGetValue("redirectTo", out var target) ? Url(target) : null, fields.TryGetValue("marker", out var marker) ? Text(marker) : null);
    }

    private static Uri Url(YamlValue value)
        => Uri.TryCreate(Text(value), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0
            ? uri : throw new FormatException("A link must be an absolute http or https URL without credentials or a fragment.");
}
