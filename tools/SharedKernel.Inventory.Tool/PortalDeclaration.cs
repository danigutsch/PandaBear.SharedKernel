using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where the portal catalog is and which page is generated from it.</summary>
/// <param name="Catalog">The repository-relative YAML file with <c>portal_catalog</c> and optionally <c>portal_group_notes</c>.</param>
/// <param name="Header">The comment that opens the page; the tool prefixes each line with <c>#</c> and ends it with the document marker.</param>
/// <param name="Output">The repository-relative path of the generated page.</param>
internal sealed record PortalDeclaration(string Catalog, string Header, string Output)
{
    /// <summary>Reads the <c>portal</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, has an unknown field or holds an invalid value.</exception>
    internal static PortalDeclaration Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "portal", ["catalog", "header", "output"], []);
        return new(GeneratorValues.Path(fields["catalog"], "portal.catalog"), GeneratorValues.Block(fields["header"], "portal.header"), GeneratorValues.Path(fields["output"], "portal.output"));
    }
}
