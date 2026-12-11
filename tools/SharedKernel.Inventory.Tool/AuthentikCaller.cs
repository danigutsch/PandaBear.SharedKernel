using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks who an Authentik token belongs to, and refuses an account whose privilege does not fit the command, before any command request.</summary>
internal static class AuthentikCaller
{
    /// <summary>Asks <c>core/users/me/</c> and returns the refusal text, or <see langword="null"/> when the token belongs to the declared account and has the privilege the role requires.</summary>
    /// <exception cref="InvalidDataException">Authentik did not report a username and a superuser flag.</exception>
    internal static async Task<string?> Refusal(AuthentikApi api, string declared, AuthentikRole role, CancellationToken ct)
    {
        var body = await api.Get("core/users/me/", ct).ConfigureAwait(false);
        if (body["user"] is not JsonObject user || user["username"] is not JsonValue name || !name.TryGetValue<string>(out var actual)
            || user["is_superuser"] is not JsonValue flag || !flag.TryGetValue<bool>(out var superuser))
        {
            throw new InvalidDataException("Authentik did not report the signed-in account.");
        }

        if (actual != declared)
        {
            return $"Refused: the Authentik token belongs to account '{actual}', but the declaration names '{declared}'. Nothing was changed.";
        }

        return (role, superuser) switch
        {
            (AuthentikRole.Operator, false) => $"Refused: Authentik account '{declared}' is not a superuser, so its listings may be silently partial and this command infers absence from listings. Nothing was changed.",
            (AuthentikRole.Delegate, true) => $"Refused: Authentik account '{declared}' is a superuser, but this command needs only delegated permissions (reset user password, add and remove group members, device permissions). Use a non-superuser account. Nothing was changed.",
            _ => null
        };
    }
}
