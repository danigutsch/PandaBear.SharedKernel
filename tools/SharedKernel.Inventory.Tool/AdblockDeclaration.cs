using SharedKernel.InfrastructureInventory;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;
using static SharedKernel.Inventory.Tool.TechnitiumSiteFile;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared Technitium blocking policy of one site.</summary>
/// <param name="Admin">Administration origin and credential reference.</param>
/// <param name="Enforce">Whether <c>apply</c> may change the server; <see langword="false"/> declares a design-only intent.</param>
/// <param name="Enabled">Whether blocking is declared to be on.</param>
/// <param name="BlockingType">Native blocking type: AnyAddress, NxDomain or CustomAddress.</param>
/// <param name="Urls">Declared block-list URLs.</param>
/// <param name="Bypass">Declared blocking bypass entries.</param>
/// <param name="Allow">Names that must stay allowed and resolvable.</param>
/// <param name="Block">Names that must stay blocked.</param>
/// <param name="Probe">A name the declared block lists are known to block.</param>
/// <param name="Prerequisites">Text shown when a design-only declaration refuses <c>apply</c>.</param>
internal sealed record AdblockDeclaration(TechnitiumAdmin Admin, bool Enforce, bool Enabled, string BlockingType, IReadOnlyList<string> Urls,
    IReadOnlyList<string> Bypass, IReadOnlyList<string> Allow, IReadOnlyList<string> Block, string Probe, IReadOnlyList<string> Prerequisites)
{
    private static readonly string[] Types = ["AnyAddress", "NxDomain", "CustomAddress"];

    /// <summary>Reads and validates the whole declaration before any credential is resolved.</summary>
    /// <exception cref="FormatException">A field is missing, unknown, duplicated, overlapping or malformed.</exception>
    internal static async Task<AdblockDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await TechnitiumSiteFile.Read(path, ct, "version", "endpoint", "admin", "mode", "blocking", "prerequisites").ConfigureAwait(false);
        var blocking = Fields(root["blocking"], "enabled", "type", "blocklistUrls", "bypass", "allow", "block", "probe");
        var mode = Text(root["mode"]);
        var type = Text(blocking["type"]);
        var urls = Unique(Strings(blocking["blocklistUrls"]), Url);
        var bypass = Unique(Strings(blocking["bypass"]), Entry);
        var allow = Unique(Strings(blocking["allow"]), Name);
        var block = Unique(Strings(blocking["block"]), Name);
        if (mode is not ("enforce" or "design_only") || !Types.Contains(type, StringComparer.Ordinal) || allow.Intersect(block).Any())
        {
            throw Invalid();
        }

        return new(TechnitiumAdmin.Read(root["endpoint"], root["admin"]), mode == "enforce", Flag(blocking["enabled"]), type, urls, bypass, allow, block,
            Name(Text(blocking["probe"])), Strings(root["prerequisites"]));
    }

    private static List<string> Unique(List<string> values, Func<string, string> normalize)
    {
        var result = values.Select(normalize).ToList();
        return result.Distinct(StringComparer.Ordinal).Count() == result.Count ? result : throw Invalid();
    }

    private static string Url(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0
            && uri.Host.Length > 0 && Plain(value) ? value : throw Invalid();

    private static string Entry(string value)
        => Plain(value) ? value : throw Invalid();

    // Technitium takes these lists comma separated, so a comma or space would silently split one entry into several.
    private static bool Plain(string value) => !value.Any(c => char.IsWhiteSpace(c) || c == ',');

    private static string Name(string value)
    {
        var name = PrimaryDnsZone.CanonicalName(value.Trim());
        var labels = name.Split('.');
        return name.Length <= 253 && labels.All(label => label.Length is > 0 and <= 63 && label.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) ? name : throw Invalid();
    }
}
