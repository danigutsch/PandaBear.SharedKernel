using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Counts the paper recovery codes that each person has left. The code values are read to be counted and are never kept, printed or returned.</summary>
internal static class AuthentikPaperCodes
{
    /// <summary>
    /// Authentik deletes a code when it is used, so the count of the codes in a person's set is exact. A set that is spent looks exactly like a full one
    /// from anywhere but here.
    /// </summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape.</exception>
    internal static async Task<SortedDictionary<string, int>> Count(AuthentikApi api, IReadOnlyList<AuthentikAccount> live, CancellationToken ct)
    {
        var names = live.ToDictionary(static account => account.Pk, static account => account.Username);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var listed in await api.List("authenticators/admin/static/", ct).ConfigureAwait(false))
        {
            var device = await api.Get($"authenticators/admin/static/{Uri.EscapeDataString(listed["pk"]?.ToString() ?? string.Empty)}/", ct).ConfigureAwait(false);
            var owner = AuthentikMfa.OwnerKey(device["user"]);
            var name = (device["user"] as JsonObject is { } nested ? AuthentikApi.Text(nested, "username") : null) ?? (owner is { } key && names.TryGetValue(key, out var found) ? found : "?");
            var left = device["token_set"] is JsonArray tokens
                ? tokens.OfType<JsonObject>().Sum(static token => (token["token"]?.ToString() ?? string.Empty).Split('\n').Count(static line => line.Trim().Length > 0))
                : 0;
            counts[name] = counts.GetValueOrDefault(name) + left;
        }

        return counts;
    }
}
