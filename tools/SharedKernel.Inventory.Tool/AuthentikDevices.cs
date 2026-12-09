using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Lists the authenticator devices of one person and refuses to name a device that is not confirmed to be theirs.</summary>
internal static class AuthentikDevices
{
    /// <summary>
    /// Maps a device class to its endpoint. A class that is not here is never deleted: the reset refuses instead, so a new kind of authenticator cannot be
    /// silently left behind on a run that claims to have reset the person.
    /// </summary>
    private static readonly Dictionary<string, string> Endpoints = new(StringComparer.Ordinal)
    {
        ["authentik_stages_authenticator_totp.totpdevice"] = "totp",
        ["authentik_stages_authenticator_webauthn.webauthndevice"] = "webauthn",
        ["authentik_stages_authenticator_static.staticdevice"] = "static",
        ["authentik_stages_authenticator_duo.duodevice"] = "duo",
        ["authentik_stages_authenticator_sms.smsdevice"] = "sms",
        ["authentik_stages_authenticator_email.emaildevice"] = "email",
    };

    /// <summary>
    /// Reads every device of the person. The combined listing does not echo the owner, so the <c>user</c> filter is all that separates this from somebody
    /// else's devices; each device is therefore confirmed against its own class listing, which does, before it can be named.
    /// </summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape, or a device is not confirmed to belong to the person.</exception>
    internal static async Task<(IReadOnlyList<AuthentikDevice> Devices, IReadOnlyList<string> Unsupported)> Read(AuthentikApi api, long pk, CancellationToken ct)
    {
        var listed = await api.Array($"authenticators/admin/all/?user={pk}", ct).ConfigureAwait(false);
        var owned = new HashSet<(string, string)>();
        foreach (var endpoint in listed.Select(static device => Endpoint(device)).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            foreach (var device in await api.List($"authenticators/admin/{endpoint}/?user={pk}", ct).ConfigureAwait(false))
            {
                if (AuthentikMfa.OwnerKey(device["user"]) == pk)
                {
                    owned.Add((endpoint, Key(device)));
                }
            }
        }

        var devices = new List<AuthentikDevice>();
        var unsupported = new List<string>();
        foreach (var device in listed)
        {
            if (Endpoint(device) is not { } endpoint)
            {
                unsupported.Add(AuthentikApi.Text(device, "meta_model_name") ?? "unknown");
                continue;
            }

            if (!owned.Contains((endpoint, Key(device))))
            {
                throw new InvalidDataException("A device is not confirmed to belong to the person.");
            }

            devices.Add(new(endpoint, Key(device), AuthentikApi.Text(device, "name") ?? "(unnamed)", AuthentikApi.Text(device, "verbose_name") ?? endpoint, AuthentikApi.Text(device, "created") ?? "-"));
        }

        return (devices, unsupported);
    }

    private static string? Endpoint(JsonObject device) => AuthentikApi.Text(device, "meta_model_name") is { } model && Endpoints.TryGetValue(model, out var endpoint) ? endpoint : null;

    private static string Key(JsonObject device) => device["pk"]?.ToString() ?? string.Empty;
}
