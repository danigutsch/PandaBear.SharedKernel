using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared configuration files of an appliance, the markers of the region that holds them and the published name that proves them.</summary>
/// <param name="Directory">Absolute directory with the <c>*.yaml</c> files, resolved against the declaration.</param>
/// <param name="Ingress">Published address that reaches the appliance through its reverse proxy, or null when none is probed.</param>
/// <param name="Region">The markers around the region of <c>configuration.yaml</c> that the delivery owns.</param>
internal sealed record HomeAssistantConfigurationSite(string Directory, Uri? Ingress, HomeAssistantManagedRegion Region)
{
    private const string DefaultBegin = "# >>> managed by the SharedKernel inventory tool, do not edit";
    private const string DefaultEnd = "# <<< managed by the SharedKernel inventory tool";

    /// <summary>Reads the section and resolves its directory against the folder of the declaration.</summary>
    /// <exception cref="FormatException">The directory, address or markers are missing or unusable.</exception>
    internal static HomeAssistantConfigurationSite Read(YamlValue value, string declarationDirectory)
    {
        var fields = Fields(value, ["directory"], ["ingress", "beginMarker", "endMarker"]);
        var directory = Text(fields["directory"]);
        var begin = fields.TryGetValue("beginMarker", out var first) ? Text(first) : DefaultBegin;
        var end = fields.TryGetValue("endMarker", out var last) ? Text(last) : DefaultEnd;
        if (directory.Length > 255 || !Marker(begin) || !Marker(end) || begin == end || begin.Contains(end, StringComparison.Ordinal) || end.Contains(begin, StringComparison.Ordinal))
        {
            throw Invalid();
        }

        return new(Path.GetFullPath(directory, declarationDirectory), fields.TryGetValue("ingress", out var ingress) ? Address(Text(ingress)) : null, new(begin, end));
    }

    private static bool Marker(string line) => line.Length <= 200 && line.StartsWith('#', StringComparison.Ordinal) && line == line.Trim();

    private static Uri Address(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0
            && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? uri : throw Invalid();

    private static FormatException Invalid() => new("Invalid Home Assistant configuration declaration.");
}
