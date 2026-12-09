using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What a site says about placement: its three hosts, the mode it is in, the facts that decide each service and where each service is declared to run today.</summary>
/// <param name="Mode">The declared mode text, or <see langword="null"/> when none was declared; it is not checked here, so that an explicit mode can answer while the declared one is broken.</param>
/// <param name="Hosts">The host names.</param>
/// <param name="Facts">The facts of every service, by name.</param>
/// <param name="Declared">Where each service is declared, by name.</param>
internal sealed record PlacementDeclaration(string? Mode, PlacementHosts Hosts, IReadOnlyDictionary<string, PlacementFactsRow> Facts, IReadOnlyDictionary<string, PlacementDeclared> Declared)
{
    /// <summary>Reads and validates the whole declaration before any decision is taken.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A key is missing, unknown or duplicated, or a host, service or declaration is malformed.</exception>
    internal static async Task<PlacementDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "hosts", "facts"], ["mode", "declared"], ct).ConfigureAwait(false);
        var hosts = ReadHosts(root["hosts"]);
        return new(root.TryGetValue("mode", out var mode) && mode.Kind == YamlValueKind.Scalar ? mode.Text : null, hosts, ReadFacts(root["facts"], hosts),
            root.TryGetValue("declared", out var declared) ? ReadDeclared(declared, hosts) : new Dictionary<string, PlacementDeclared>(StringComparer.Ordinal));
    }

    private static PlacementHosts ReadHosts(YamlValue node)
    {
        var fields = Fields(node, "storage", "general", "appliance");
        var hosts = new PlacementHosts(Name(fields["storage"], "A host name"), Name(fields["general"], "A host name"), Name(fields["appliance"], "A host name"));
        return hosts.Names.Distinct(StringComparer.Ordinal).Count() == 3 ? hosts : throw new FormatException("The three hosts must have three different names.");
    }

    private static Dictionary<string, PlacementFactsRow> ReadFacts(YamlValue node, PlacementHosts hosts)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException("facts must be a mapping of service to its facts.");
        }

        var rows = new Dictionary<string, PlacementFactsRow>(StringComparer.Ordinal);
        foreach (var (key, row) in node.Entries)
        {
            var name = Name(key, "A service name");
            var read = PlacementYamlKeys.Ambiguous(key) is { } refusal ? new PlacementFactsRow(name, null, $"{name}: {refusal}") : PlacementFactsReader.Read(name, row, hosts);
            if (!rows.TryAdd(name, read))
            {
                throw new FormatException("A service has two rows of facts.");
            }
        }

        return rows;
    }

    private static Dictionary<string, PlacementDeclared> ReadDeclared(YamlValue node, PlacementHosts hosts)
    {
        var result = new Dictionary<string, PlacementDeclared>(StringComparer.Ordinal);
        foreach (var item in Items(node))
        {
            var fields = Fields(item, ["service", "host", "source"], ["movable", "planned"]);
            var service = Name(fields["service"], "A service name");
            var host = Text(fields["host"]);
            if (!hosts.Contains(host) || Text(fields["source"]) is not { Length: <= 64 } source)
            {
                throw new FormatException("A declared service names one of the three hosts and a source of at most 64 characters.");
            }

            var entry = new PlacementDeclared(host, source, fields.TryGetValue("movable", out var movable) && Flag(movable), fields.TryGetValue("planned", out var planned) && Flag(planned));
            result[service] = result.TryGetValue(service, out var known)
                ? known.Host == host ? known : known with { Conflict = $"{source} says {host}, {known.Source} says {known.Host}" }
                : entry;
        }

        return result;
    }

    private static string Name(YamlValue value, string what)
        => Text(value) is { Length: <= 128 } text && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? text : throw new FormatException($"{what} is invalid.");
}
