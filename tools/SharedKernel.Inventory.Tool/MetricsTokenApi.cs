using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates and removes the dedicated metrics user and its token over an administration session.</summary>
/// <param name="admin">The authenticated administration session.</param>
/// <param name="anonymous">A session that sends no bearer, used where the native API takes the new user's own credentials.</param>
internal sealed class MetricsTokenApi(TechnitiumApi admin, TechnitiumApi anonymous)
{
    /// <summary>Reports whether a user of that name exists.</summary>
    /// <exception cref="InvalidDataException">The user list is incomplete.</exception>
    internal async Task<bool> UserExists(string user, CancellationToken ct)
    {
        var response = await admin.Post("admin/users/list", [], ct).ConfigureAwait(false);
        var users = response["response"]?["users"] as JsonArray ?? throw new InvalidDataException("Incomplete DNS administration response.");
        return users.Any(item => string.Equals((string?)item?["username"], user, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Creates the user with a password that the caller drops after minting.</summary>
    internal async Task CreateUser(string user, string password, CancellationToken ct)
        => _ = await admin.Post("admin/users/create", new() { ["user"] = user, ["pass"] = password, ["displayName"] = "Metrics scrape" }, ct).ConfigureAwait(false);

    /// <summary>Grants the user Dashboard view only: no modify and no delete.</summary>
    internal async Task AllowDashboardView(string user, CancellationToken ct)
        => _ = await admin.Post("admin/permissions/set", new() { ["section"] = "Dashboard", ["userPermissions"] = user + "|true|false|false" }, ct).ConfigureAwait(false);

    /// <summary>Mints a token that never expires and carries the user's rights.</summary>
    /// <exception cref="InvalidDataException">The response lacks a token.</exception>
    internal async Task<string> CreateToken(string user, string password, string name, CancellationToken ct)
    {
        var response = await anonymous.Post("user/createToken", new() { ["user"] = user, ["pass"] = password, ["tokenName"] = name }, ct).ConfigureAwait(false);
        return (string?)response["token"] is { Length: > 0 } token ? token : throw new InvalidDataException("The token response was incomplete.");
    }

    /// <summary>Revokes the token by its partial token, which is its first sixteen characters.</summary>
    internal async Task Revoke(string token, CancellationToken ct)
        => _ = await admin.Post("admin/sessions/delete", new() { ["partialToken"] = token[..Math.Min(16, token.Length)] }, ct).ConfigureAwait(false);

    /// <summary>Deletes a user that this run created.</summary>
    internal async Task DeleteUser(string user, CancellationToken ct)
        => _ = await admin.Post("admin/users/delete", new() { ["user"] = user }, ct).ConfigureAwait(false);
}
