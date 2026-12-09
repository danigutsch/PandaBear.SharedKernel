using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Applies a people plan. It sets only the managed fields and memberships, never a password, and never deletes anything.</summary>
internal static class AuthentikPeopleWriter
{
    /// <summary>Creates the account without a password and without groups, then joins each declared group. Returns its key.</summary>
    /// <exception cref="HttpRequestException">Authentik refused a request.</exception>
    /// <exception cref="InvalidDataException">The answer has no key.</exception>
    internal static async Task<long> Create(AuthentikApi api, AuthentikPerson person, string path, IReadOnlyDictionary<string, string> groups, CancellationToken ct)
    {
        var body = new JsonObject { ["username"] = person.Username, ["name"] = person.DisplayName, ["email"] = person.Email, ["is_active"] = true, ["path"] = path, ["groups"] = new JsonArray() };
        var created = await api.Send(HttpMethod.Post, "core/users/", body, ct).ConfigureAwait(false) as JsonObject;
        var pk = created?["pk"] is JsonValue { } value && value.TryGetValue<long>(out var key) ? key : throw new InvalidDataException("Authentik did not return the new account.");
        foreach (var group in person.Groups)
        {
            await Join(api, groups[group], pk, ct).ConfigureAwait(false);
        }

        return pk;
    }

    /// <summary>Sets the differing fields to their declared values.</summary>
    /// <exception cref="HttpRequestException">Authentik refused the request.</exception>
    internal static async Task Update(AuthentikApi api, AuthentikFieldChange change, CancellationToken ct)
    {
        var body = new JsonObject();
        foreach (var difference in change.Differences)
        {
            body[difference.Field] = difference.Field == "is_active" ? true : JsonValue.Create(difference.Expected);
        }

        await api.Send(HttpMethod.Patch, $"core/users/{change.Pk}/", body, ct).ConfigureAwait(false);
    }

    /// <summary>Adds the account to a group.</summary>
    /// <exception cref="HttpRequestException">Authentik refused the request.</exception>
    internal static async Task Join(AuthentikApi api, string groupPk, long pk, CancellationToken ct)
        => await api.Send(HttpMethod.Post, $"core/groups/{Uri.EscapeDataString(groupPk)}/add_user/", new JsonObject { ["pk"] = pk }, ct).ConfigureAwait(false);

    /// <summary>Removes the account from a group.</summary>
    /// <exception cref="HttpRequestException">Authentik refused the request.</exception>
    internal static async Task Leave(AuthentikApi api, string groupPk, long pk, CancellationToken ct)
        => await api.Send(HttpMethod.Post, $"core/groups/{Uri.EscapeDataString(groupPk)}/remove_user/", new JsonObject { ["pk"] = pk }, ct).ConfigureAwait(false);
}
