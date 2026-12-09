using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>The portal catalog: every service the lab publishes once, with how it is authenticated. Everything is checked before a page is rendered.</summary>
/// <param name="Entries">The services in catalog order.</param>
/// <param name="GroupNotes">The comment above each portal section, by section name.</param>
internal sealed record PortalCatalog(IReadOnlyList<PortalEntry> Entries, IReadOnlyDictionary<string, string> GroupNotes)
{
    private const int MaxEntries = 1000;
    private static readonly string[] Required = ["host", "auth"];
    private static readonly string[] Optional = ["tile", "group", "description", "web", "reason", "slug", "audience", "note"];

    /// <summary>Reads and validates the catalog file.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="reference">The repository-relative catalog path.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="FormatException">The catalog has an unknown field, a duplicate host or slug, an invalid value, or a note for a section that has no tile.</exception>
    internal static async Task<PortalCatalog> Read(string directory, string reference, CancellationToken ct)
    {
        var root = await GeneratorInputs.Yaml(directory, reference, ct).ConfigureAwait(false);
        var items = GeneratorMapping.List(GeneratorMapping.Find(root, "portal_catalog") ?? throw new FormatException("The file lacks the list 'portal_catalog'."), "portal_catalog");
        if (items.Count is 0 or > MaxEntries)
        {
            throw new FormatException("portal_catalog must list between 1 and 1000 services.");
        }

        var entries = items.Select(Entry).ToArray();
        RequireUnique(entries.Select(static entry => entry.Host), "host");
        RequireUnique(entries.Select(static entry => entry.Slug).OfType<string>(), "slug");
        var notes = ReadNotes(GeneratorMapping.Find(root, "portal_group_notes"));
        var groups = entries.Where(static entry => entry.Tile is not null).Select(static entry => entry.Group).ToHashSet(StringComparer.Ordinal);
        return notes.Keys.All(groups.Contains) ? new(entries, notes) : throw new FormatException("portal_group_notes names a section that no tile belongs to.");
    }

    private static PortalEntry Entry(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "A portal_catalog entry", Required, Optional);
        var host = GeneratorValues.Label(fields["host"], "host");
        var auth = GeneratorValues.Line(fields["auth"], $"{host}: auth");
        string? Text(string key) => fields.TryGetValue(key, out var value) ? GeneratorValues.Line(value, $"{host}: {key}") : null;
        var entry = new PortalEntry(host, auth, Text("tile"), Text("group"), Text("description"), !fields.TryGetValue("web", out var web) || GeneratorValues.Flag(web, $"{host}: web"), Text("slug"),
            Text("audience"), fields.TryGetValue("note", out var note) ? GeneratorValues.Block(note, $"{host}: note") : null);
        Check(entry, fields.ContainsKey("reason"));
        return entry;
    }

    private static void Check(PortalEntry entry, bool hasReason)
    {
        var problem = AuthProblem(entry, hasReason) ?? TileProblem(entry);
        if (problem is not null)
        {
            throw new FormatException($"{entry.Host}: {problem}.");
        }
    }

    private static string? AuthProblem(PortalEntry entry, bool hasReason)
    {
        var gated = entry.Auth is "oidc" or "forward_auth";
        return entry switch
        {
            _ when entry.Auth is not ("oidc" or "forward_auth" or "self" or "none") => "auth must be oidc, forward_auth, self or none",
            _ when gated && (entry.Slug is null || entry.Audience is not ("family" or "operator")) => "a gated service needs a slug and an audience of family or operator",
            _ when !gated && (entry.Slug is not null || entry.Audience is not null) => "a service the identity provider does not gate carries no slug or audience",
            _ when !gated && !hasReason => "an ungated service must state its reason",
            _ => null
        };
    }

    private static string? TileProblem(PortalEntry entry)
        => entry switch
        {
            { Tile: not null, Group: null } or { Tile: not null, Description: null } => "a tile needs a group and a description",
            { Tile: null, Group: not null } => "a service with no tile has no group",
            _ => null
        };

    private static Dictionary<string, string> ReadNotes(YamlValue? node)
    {
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in node?.Entries ?? [])
        {
            if (!notes.TryAdd(GeneratorValues.Line(key, "A group note name"), GeneratorValues.Block(value, "A group note")))
            {
                throw new FormatException("portal_group_notes repeats a section.");
            }
        }

        return notes;
    }

    private static void RequireUnique(IEnumerable<string> values, string what)
    {
        var all = values.ToArray();
        if (all.Distinct(StringComparer.Ordinal).Count() != all.Length)
        {
            throw new FormatException($"portal_catalog lists a {what} twice.");
        }
    }
}
