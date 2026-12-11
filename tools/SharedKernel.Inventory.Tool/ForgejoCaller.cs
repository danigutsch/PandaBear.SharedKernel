using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks who a Forgejo token belongs to, and refuses an account whose privilege does not fit the command, before any command request.</summary>
internal static class ForgejoCaller
{
    /// <summary>Asks <c>GET user</c> and returns the refusal text, or <see langword="null"/> when the token belongs to the declared account and has the privilege the role requires.</summary>
    /// <exception cref="InvalidDataException">Forgejo did not report a login and an administrator flag.</exception>
    internal static async Task<string?> Refusal(ForgejoApi api, string declared, ForgejoRole role, CancellationToken ct)
    {
        var body = await api.Send(HttpMethod.Get, "user", null, ct).ConfigureAwait(false);
        if (body is not JsonObject user || user["login"] is not JsonValue name || !name.TryGetValue<string>(out var actual)
            || user["is_admin"] is not JsonValue flag || !flag.TryGetValue<bool>(out var administrator))
        {
            throw new InvalidDataException("Forgejo did not report the signed-in account.");
        }

        if (!string.Equals(actual, declared, StringComparison.OrdinalIgnoreCase))
        {
            return $"Refused: the Forgejo token belongs to account '{actual}', but the declaration names '{declared}'. Nothing was changed.";
        }

        return (role, administrator) switch
        {
            (ForgejoRole.SiteAdmin, false) => $"Refused: Forgejo account '{declared}' is not a site administrator, but this command uses the /admin routes or needs a listing of every repository. Nothing was changed.",
            (ForgejoRole.Owner, true) => $"Refused: Forgejo account '{declared}' is a site administrator, but this command needs only repository or organization owner rights. Use a non-administrator account. Nothing was changed.",
            _ => null
        };
    }
}
