using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the lab expects Authentik to hold, by kind, and which objects live only in the database on purpose.</summary>
/// <param name="Declared">The declared identities of each kind, keyed by the name of the kind.</param>
/// <param name="LiveOnly">The objects that are allowed to exist undeclared, each with its reason.</param>
internal sealed record AuthentikAuditDeclaration(IReadOnlyDictionary<string, IReadOnlySet<string>> Declared, IReadOnlyList<AuthentikLiveOnly> LiveOnly)
{
    private const int MaxLength = 256;

    /// <summary>Returns the reason that an object is recorded as live-only, or <see langword="null"/> when it is not.</summary>
    internal string? ReasonFor(string kind, string identity) => LiveOnly.FirstOrDefault(entry => entry.Kind == kind && entry.Identity == identity)?.Reason;

    /// <summary>Reads the <c>audit</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous, unknown or holds an entry without a reason.</exception>
    internal static AuthentikAuditDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, ["declared"], ["liveOnly"]);
        var declared = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        var lists = Fields(fields["declared"], [], [.. AuthentikKind.All.Select(static kind => kind.Key)]);
        foreach (var kind in AuthentikKind.All)
        {
            var identities = lists.TryGetValue(kind.Key, out var list) ? Items(list).Select(Identity).ToArray() : [];
            if (identities.Distinct(StringComparer.Ordinal).Count() != identities.Length)
            {
                throw new FormatException($"audit.declared.{kind.Key} lists an identity twice.");
            }

            declared[kind.Name] = identities.ToHashSet(StringComparer.Ordinal);
        }

        var liveOnly = fields.TryGetValue("liveOnly", out var entries) ? Items(entries).Select(ReadLiveOnly).ToArray() : [];
        if (liveOnly.Select(static entry => (entry.Kind, entry.Identity)).Distinct().Count() != liveOnly.Length)
        {
            throw new FormatException("audit.liveOnly lists an object twice.");
        }

        return new(declared, liveOnly);
    }

    private static AuthentikLiveOnly ReadLiveOnly(YamlValue node)
    {
        var fields = Fields(node, "kind", "identity", "reason");
        var key = Text(fields["kind"]);
        var kind = AuthentikKind.All.FirstOrDefault(candidate => candidate.Key == key) ?? throw new FormatException($"audit.liveOnly kind '{key}' is not an audited kind.");
        return new(kind.Name, Identity(fields["identity"]), Identity(fields["reason"]));
    }

    private static string Identity(YamlValue value) => Text(value) is { Length: <= MaxLength } text && text == text.Trim() ? text : throw new FormatException("An audit identity or reason is invalid.");
}
