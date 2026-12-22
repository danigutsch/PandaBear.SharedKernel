using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the declared administrators who hold no confirmed second factor.</summary>
internal static class AuthentikMfa
{
    /// <summary>Reads the TOTP and WebAuthn devices; either kind satisfies a step-up stage. Returns the declared members of the admin group with no confirmed device, in username order.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape.</exception>
    public static async Task<IReadOnlyList<string>> MissingAdmins(AuthentikApi api, AuthentikPeopleDeclaration declaration, IReadOnlyList<AuthentikAccount> live, CancellationToken ct)
    {
        var totp = await api.List("authenticators/admin/totp/", ct).ConfigureAwait(false);
        var webauthn = await api.List("authenticators/admin/webauthn/", ct).ConfigureAwait(false);
        var devices = totp.Concat(webauthn);
        var enrolled = devices.Where(static device => device["confirmed"] is not JsonValue { } flag || !flag.TryGetValue<bool>(out var confirmed) || confirmed)
            .Select(static device => OwnerKey(device["user"])).OfType<long>().ToHashSet();
        var keys = live.ToDictionary(static account => account.Username, static account => account.Pk, StringComparer.Ordinal);
        return [.. declaration.Members.Where(person => person.Groups.Contains(declaration.AdminGroup!, StringComparer.Ordinal))
            .Select(static person => person.Username).Order(StringComparer.Ordinal).Where(name => !keys.TryGetValue(name, out var pk) || !enrolled.Contains(pk))];
    }

    /// <summary>Reads the owner of a device: TOTP devices report a key, WebAuthn devices report a nested user object.</summary>
    public static long? OwnerKey(JsonNode? owner)
    {
        var node = owner is JsonObject nested ? nested["pk"] : owner;
        return node is JsonValue value && value.TryGetValue<long>(out var key) ? key : null;
    }
}
