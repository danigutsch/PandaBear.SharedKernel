using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Lists every audited kind with GET requests only and decides, for each live object, whether the declaration accounts for it.</summary>
internal static class AuthentikAuditClassifier
{
    /// <summary>Walks every page of every kind and classifies each object. The raw objects never leave this method.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape.</exception>
    internal static async Task<IReadOnlyList<AuthentikObjectRow>> Classify(AuthentikApi api, AuthentikAuditDeclaration audit, CancellationToken ct)
    {
        var rows = new List<AuthentikObjectRow>();
        foreach (var kind in AuthentikKind.All)
        {
            foreach (var live in await api.List(kind.Path, ct).ConfigureAwait(false))
            {
                rows.Add(Classify(kind, live, audit));
            }
        }

        return rows;
    }

    private static AuthentikObjectRow Classify(AuthentikKind kind, JsonObject live, AuthentikAuditDeclaration audit)
    {
        var identity = kind.Fields.Select(field => AuthentikApi.Text(live, field)).FirstOrDefault(static value => value is not null) ?? $"<no {string.Join('/', kind.Fields)}: pk {live["pk"]}>";
        var managed = AuthentikApi.Text(live, "managed");
        var declared = audit.Declared[kind.Name];
        var verdict = kind.Fields.Select(field => AuthentikApi.Text(live, field)).Any(value => value is not null && declared.Contains(value)) ? AuthentikVerdict.Declared
            : audit.ReasonFor(kind.Name, identity) is not null ? AuthentikVerdict.LiveOnly
            : managed is not null ? AuthentikVerdict.Managed
            : AuthentikVerdict.Unaccounted;
        return new(kind.Name, identity, managed, verdict);
    }
}
