using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>The inputs of the machine-readable interface and where it is written.</summary>
/// <param name="Endpoints">The repository-relative YAML file with the <c>lab_interface</c> list.</param>
/// <param name="PortalCatalog">The portal catalog that decides each endpoint's URL and gate.</param>
/// <param name="DhcpFile">The YAML file whose <c>technitium_dhcp.scope.dns_servers</c> are the resolvers that clients are handed.</param>
/// <param name="GeneratedBy">The text of the <c>generated_by</c> field.</param>
/// <param name="Source">The text of the <c>source</c> field.</param>
/// <param name="Output">The repository-relative path of the JSON file.</param>
internal sealed record InterfaceDeclaration(string Endpoints, string PortalCatalog, string DhcpFile, string GeneratedBy, string Source, string Output)
{
    /// <summary>Reads the <c>interface</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, has an unknown field or holds an invalid value.</exception>
    internal static InterfaceDeclaration Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "interface", ["endpoints", "portalCatalog", "dhcpFile", "generatedBy", "source", "output"], []);
        return new(GeneratorValues.Path(fields["endpoints"], "interface.endpoints"), GeneratorValues.Path(fields["portalCatalog"], "interface.portalCatalog"), GeneratorValues.Path(fields["dhcpFile"], "interface.dhcpFile"),
            GeneratorValues.Line(fields["generatedBy"], "interface.generatedBy"), GeneratorValues.Line(fields["source"], "interface.source"), GeneratorValues.Path(fields["output"], "interface.output"));
    }
}
