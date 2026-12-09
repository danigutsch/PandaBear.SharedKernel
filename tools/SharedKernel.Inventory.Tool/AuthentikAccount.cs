using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The part of a live Authentik user that the people commands read. Nothing else of the user, such as its attributes, is kept.</summary>
/// <param name="Pk">The numeric key that every audit event refers to.</param>
/// <param name="Username">The login name.</param>
/// <param name="Name">The display name.</param>
/// <param name="Email">The address, empty when the user has none.</param>
/// <param name="IsActive">Whether the account can authenticate.</param>
/// <param name="IsSuperuser">Whether the account administers Authentik.</param>
/// <param name="Groups">The names of the groups the account is a member of.</param>
/// <param name="HasPasswordDate">Whether Authentik reports a password change date. Authentik stamps one even for an unusable password, so this only ever finds some of the accounts without a password.</param>
internal sealed record AuthentikAccount(long Pk, string Username, string Name, string Email, bool IsActive, bool IsSuperuser, IReadOnlySet<string> Groups, bool HasPasswordDate)
{
    /// <summary>Reads one listed user.</summary>
    /// <exception cref="InvalidDataException">The user has no key or login name.</exception>
    internal static AuthentikAccount From(JsonObject user)
    {
        var groups = user["groups_obj"] is JsonArray listed
            ? listed.OfType<JsonObject>().Select(static group => AuthentikApi.Text(group, "name")).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : [];
        return new(user["pk"] is JsonValue { } pk && pk.TryGetValue<long>(out var key) ? key : throw new InvalidDataException("An Authentik user has no key."),
            AuthentikApi.Text(user, "username") ?? throw new InvalidDataException("An Authentik user has no username."), AuthentikApi.Text(user, "name") ?? string.Empty,
            AuthentikApi.Text(user, "email") ?? string.Empty, Flag(user, "is_active"), Flag(user, "is_superuser"), groups, AuthentikApi.Text(user, "password_change_date") is not null);
    }

    private static bool Flag(JsonObject user, string name) => user[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
