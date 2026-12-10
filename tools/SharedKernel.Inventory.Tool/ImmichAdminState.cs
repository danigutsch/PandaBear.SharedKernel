using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What an administrator can read from an Immich instance: the own display name, every account and the settings.</summary>
/// <param name="Name">The display name of the logged-in administrator.</param>
/// <param name="Users">Every account.</param>
/// <param name="Config">The complete settings document, which a write must send back whole.</param>
internal sealed record ImmichAdminState(string Name, IReadOnlyList<ImmichUser> Users, JsonObject Config)
{
    /// <summary>Reads the state with the session that <paramref name="api"/> holds.</summary>
    /// <exception cref="InvalidDataException">A response is not in the documented shape.</exception>
    internal static async Task<ImmichAdminState> Read(ImmichApi api, CancellationToken ct)
    {
        var me = await api.Send(HttpMethod.Get, "users/me", null, ct).ConfigureAwait(false) as JsonObject ?? throw Malformed();
        var users = await api.Send(HttpMethod.Get, "admin/users", null, ct).ConfigureAwait(false) as JsonArray ?? throw Malformed();
        var config = await api.Send(HttpMethod.Get, "system-config", null, ct).ConfigureAwait(false) as JsonObject ?? throw Malformed();
        return new(Text(me, "name"), [.. users.Select(static node => node as JsonObject ?? throw Malformed()).Select(static user => new ImmichUser(Text(user, "id"), Text(user, "email"), Flag(user, "isAdmin")))], config);
    }

    private static string Text(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw Malformed();

    private static bool Flag(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw Malformed();

    private static InvalidDataException Malformed() => new("The Immich response was incomplete or not in the documented shape.");
}
