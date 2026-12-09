using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>One account as Home Assistant lists it.</summary>
/// <param name="Id">Opaque account identifier.</param>
/// <param name="Username">Login of the local credential, or null when the account has none.</param>
/// <param name="IsOwner">Whether the account is the permanent owner.</param>
/// <param name="IsSystem">Whether Home Assistant generated the account for itself.</param>
/// <param name="Groups">Identifiers of the permission groups of the account.</param>
internal sealed record HomeAssistantUser(string Id, string? Username, bool IsOwner, bool IsSystem, IReadOnlyList<string> Groups)
{
    /// <summary>Parses the account listing of the native authentication command.</summary>
    /// <exception cref="InvalidDataException">The listing is not an array of accounts that carry identifiers.</exception>
    internal static IReadOnlyList<HomeAssistantUser> ParseAll(JsonNode? listing)
    {
        if (listing is not JsonArray rows)
        {
            throw Invalid();
        }

        return [.. rows.Select(Parse)];
    }

    private static HomeAssistantUser Parse(JsonNode? row)
    {
        if (row is not JsonObject user || user["id"] is not JsonValue id || !id.TryGetValue<string>(out var identifier) || string.IsNullOrEmpty(identifier))
        {
            throw Invalid();
        }

        var username = user["username"] is JsonValue login && login.TryGetValue<string>(out var name) && name.Length > 0 ? name : null;
        var groups = user["group_ids"] is JsonArray array ? array.Select(static group => group is JsonValue name && name.TryGetValue<string>(out var text) ? text : null).OfType<string>().ToArray() : [];
        return new(identifier, username, Flag(user["is_owner"]), Flag(user["system_generated"]), groups);
    }

    private static bool Flag(JsonNode? value) => value is JsonValue flag && flag.TryGetValue<bool>(out var result) && result;

    private static InvalidDataException Invalid() => new("The native Home Assistant response was incomplete or refused.");
}
