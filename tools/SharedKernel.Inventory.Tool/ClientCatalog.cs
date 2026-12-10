using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>The client catalog: which app opens each service on each platform, or why none does. Structure and vocabulary are checked here; coverage and references by <see cref="ClientCatalogRules"/>.</summary>
/// <param name="Entries">The services in catalog order.</param>
internal sealed record ClientCatalog(IReadOnlyList<ClientEntry> Entries)
{
    private const int MaxEntries = 500;
    private static readonly string[] EntryRequired = ["service", "label", "reach", "host", "clients"];
    private static readonly string[] EntryOptional = ["status", "app", "protocol", "gaps"];

    /// <summary>Reads and validates the catalog file.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="declaration">The declared hosts and files.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="FormatException">An entry has an unknown field, a duplicate service, an unknown platform, route or machine, or an invalid value.</exception>
    internal static async Task<ClientCatalog> Read(string directory, ClientMatrixDeclaration declaration, CancellationToken ct)
    {
        var items = await GeneratorInputs.ListField(directory, declaration.Catalog, "client_catalog", ct).ConfigureAwait(false);
        if (items.Count is 0 or > MaxEntries)
        {
            throw new FormatException("client_catalog must list between 1 and 500 services.");
        }

        var entries = items.Select(item => Entry(item, directory, declaration)).ToArray();
        return entries.Select(static entry => entry.Service).Distinct(StringComparer.Ordinal).Count() == entries.Length ? new(entries) : throw new FormatException("client_catalog tags a service twice.");
    }

    private static ClientEntry Entry(YamlValue node, string directory, ClientMatrixDeclaration declaration)
    {
        var fields = GeneratorMapping.Read(node, "A client_catalog entry", EntryRequired, EntryOptional);
        var service = GeneratorValues.Identifier(fields["service"], "service");
        var reach = GeneratorValues.Line(fields["reach"], $"{service}: reach");
        var host = GeneratorValues.Line(fields["host"], $"{service}: host");
        var status = fields.TryGetValue("status", out var value) ? GeneratorValues.Line(value, $"{service}: status") : "live";
        if (!ClientVocabulary.Required.ContainsKey(reach) || !declaration.Hosts.ContainsKey(host) || status is not ("live" or "planned"))
        {
            throw new FormatException($"{service}: reach must be family or operator, host a declared machine and status live or planned.");
        }

        var clients = GeneratorMapping.List(fields["clients"], $"{service}: clients").Select(client => Client(service, client, directory)).ToArray();
        var gaps = fields.TryGetValue("gaps", out var gapNode) ? Gaps(service, gapNode, declaration) : [];
        return new(service, GeneratorValues.Line(fields["label"], $"{service}: label"), reach, host, status == "planned", fields.TryGetValue("app", out var app) ? GeneratorValues.Identifier(app, $"{service}: app") : null, clients, gaps);
    }

    private static ClientApp Client(string service, YamlValue node, string directory)
    {
        var fields = GeneratorMapping.Read(node, $"{service}: a client", ["name", "role", "upstream", "install"], ["doc"]);
        var name = GeneratorValues.Line(fields["name"], $"{service}: client name");
        var role = GeneratorValues.Line(fields["role"], $"{service}/{name}: role");
        var upstream = GeneratorValues.Line(fields["upstream"], $"{service}/{name}: upstream");
        if (role is not ("primary" or "alternate") || !Uri.TryCreate(upstream, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0 || upstream.IndexOfAny([' ', '(', ')', '<', '>', '|']) >= 0)
        {
            throw new FormatException($"{service}/{name}: role must be primary or alternate and upstream a plain http(s) address.");
        }

        if (fields.TryGetValue("doc", out var doc) && !File.Exists(Path.Join(directory, GeneratorValues.Path(doc, $"{service}/{name}: doc"))))
        {
            throw new FormatException($"{service}/{name}: the referenced doc does not exist.");
        }

        return new(name, role, upstream, Installs($"{service}/{name}", fields["install"]));
    }

    private static Dictionary<string, ClientInstall> Installs(string what, YamlValue node)
    {
        var installs = new Dictionary<string, ClientInstall>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var platform = GeneratorValues.Line(key, $"{what}: platform");
            var fields = GeneratorMapping.Read(value, $"{what}: {platform}", ["channel"], ["ref"]);
            var channel = GeneratorValues.Line(fields["channel"], $"{what}: channel");
            var reference = fields.TryGetValue("ref", out var text) ? GeneratorValues.Line(text, $"{what}: ref") : null;
            if (!ClientVocabulary.Channels.TryGetValue(platform, out var allowed) || !allowed.Contains(channel) || reference?.IndexOfAny(['`', '|']) >= 0 || !installs.TryAdd(platform, new(channel, reference)))
            {
                throw new FormatException($"{what}: {platform} needs a known platform, a route that platform has and a plain reference, once.");
            }
        }

        return installs.Count > 0 ? installs : throw new FormatException($"{what}: no install route.");
    }

    private static Dictionary<string, string> Gaps(string service, YamlValue node, ClientMatrixDeclaration declaration)
    {
        var gaps = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var platform = GeneratorValues.Line(key, $"{service}: gap platform");
            var reason = string.Join(' ', GeneratorValues.Block(value, $"{service}: the {platform} gap").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (!ClientVocabulary.Platforms.Contains(platform) || !Decides(reason, declaration) || !gaps.TryAdd(platform, reason))
            {
                throw new FormatException($"{service}: the {platform} gap must name a known platform once and open with \"{declaration.AcceptedMarker}\" or \"{declaration.TrackerMarker}<n>\".");
            }
        }

        return gaps;
    }

    private static bool Decides(string reason, ClientMatrixDeclaration declaration)
    {
        if (reason.StartsWith(declaration.AcceptedMarker, StringComparison.Ordinal))
        {
            return true;
        }

        var prefix = declaration.TrackerMarker;
        return reason.StartsWith(prefix, StringComparison.Ordinal) && reason.Length > prefix.Length && char.IsAsciiDigit(reason[prefix.Length]);
    }
}
