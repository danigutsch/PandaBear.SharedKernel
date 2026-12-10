using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where the client catalog and the files that decide where each service runs are, and which page is generated.</summary>
/// <param name="Catalog">The repository-relative YAML file with the <c>client_catalog</c> list.</param>
/// <param name="Header">The markdown that opens the page.</param>
/// <param name="Output">The repository-relative path of the generated page.</param>
/// <param name="Hosts">The machines a service may run on: key to the name shown in the table.</param>
/// <param name="AppsFile">The YAML file with <c>truenas_apps</c> and <c>truenas_app_placement</c>.</param>
/// <param name="StandbyFile">The YAML file with <c>standby_stacks</c>.</param>
/// <param name="AcceptedMarker">The text that a gap's reason opens with when the gap is accepted, such as <c>Accepted.</c>.</param>
/// <param name="TrackerMarker">The text before an issue number that a gap's reason opens with when the gap is tracked, such as <c>Tracked as forge #</c>.</param>
/// <param name="PortalCatalog">The portal catalog to cross-check services and reach against, or <see langword="null"/>.</param>
/// <param name="FamilyGroup">The portal tile group that counts as family-facing besides the family audience, or <see langword="null"/>.</param>
internal sealed record ClientMatrixDeclaration(string Catalog, string Header, string Output, IReadOnlyDictionary<string, string> Hosts, string AppsFile, string StandbyFile, string AcceptedMarker, string TrackerMarker, string? PortalCatalog, string? FamilyGroup)
{
    /// <summary>Reads the <c>clients</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, has an unknown field or holds an invalid value.</exception>
    internal static ClientMatrixDeclaration Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "clients", ["catalog", "header", "output", "hosts", "appsFile", "standbyFile", "acceptedMarker", "trackerMarker"], ["portalCatalog", "familyGroup"]);
        var hosts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (fields["hosts"].Kind != YamlValueKind.Mapping || fields["hosts"].Tag is not null)
        {
            throw new FormatException("clients.hosts must be a mapping.");
        }

        foreach (var (key, value) in fields["hosts"].Entries)
        {
            if (!hosts.TryAdd(GeneratorValues.Identifier(key, "A host key"), GeneratorValues.Line(value, "A host name")))
            {
                throw new FormatException("clients.hosts repeats a machine.");
            }
        }

        return new(GeneratorValues.Path(fields["catalog"], "clients.catalog"), GeneratorValues.Block(fields["header"], "clients.header"), GeneratorValues.Path(fields["output"], "clients.output"),
            hosts.Count > 0 ? hosts : throw new FormatException("clients.hosts must name at least one machine."), GeneratorValues.Path(fields["appsFile"], "clients.appsFile"),
            GeneratorValues.Path(fields["standbyFile"], "clients.standbyFile"), GeneratorValues.Line(fields["acceptedMarker"], "clients.acceptedMarker"), GeneratorValues.Line(fields["trackerMarker"], "clients.trackerMarker"),
            fields.TryGetValue("portalCatalog", out var portal) ? GeneratorValues.Path(portal, "clients.portalCatalog") : null,
            fields.TryGetValue("familyGroup", out var family) ? GeneratorValues.Line(family, "clients.familyGroup") : null);
    }
}
