using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the scalars of OpenCloud declarations and names their single failure.</summary>
internal static class OpenCloudSiteFile
{
    /// <summary>Reads a trimmed scalar that satisfies <paramref name="accept"/>.</summary>
    /// <exception cref="FormatException">The value is not a usable scalar or is refused by the check.</exception>
    internal static string Scalar(YamlValue value, Func<string, bool> accept)
        => Text(value) is var text && text == text.Trim() && accept(text) ? text : throw Invalid();

    /// <summary>Creates the single failure for every malformed OpenCloud declaration.</summary>
    internal static FormatException Invalid() => new("Invalid OpenCloud declaration.");
}
