using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks who an Immich API key belongs to, and refuses a key whose owner is an administrator or is not the declared account, before any photo request.</summary>
internal static class ImmichCaller
{
    /// <summary>Asks <c>users/me</c> and returns the refusal text, or <see langword="null"/> when the key belongs to the declared, non-administrator account.</summary>
    /// <exception cref="HttpRequestException">Immich failed for a reason other than refusing the key.</exception>
    /// <exception cref="InvalidDataException">Immich answered without an email and an administrator flag.</exception>
    internal static async Task<string?> Refusal(ImmichApi api, string declared, CancellationToken ct)
    {
        var (status, body) = await api.Try(HttpMethod.Get, "users/me", null, ct).ConfigureAwait(false);
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return $"Refused: Immich did not accept the API key of account '{declared}' to read its own account, so its owner cannot be checked. The key needs exactly asset.upload, asset.statistics and user.read (read only to prove the owner is not an administrator). Nothing was uploaded.";
        }

        if (status != HttpStatusCode.OK)
        {
            throw new HttpRequestException("Immich refused the request.", null, status);
        }

        if (body is not JsonObject user || user["email"] is not JsonValue email || !email.TryGetValue<string>(out var actual)
            || user["isAdmin"] is not JsonValue flag || !flag.TryGetValue<bool>(out var administrator))
        {
            throw new InvalidDataException("Immich did not report the key's account.");
        }

        if (!string.Equals(actual, declared, StringComparison.OrdinalIgnoreCase))
        {
            return $"Refused: the Immich API key belongs to account '{actual}', but the declaration names '{declared}'. Nothing was uploaded.";
        }

        return administrator
            ? $"Refused: Immich account '{declared}' is an administrator, but photo commands need only asset.upload and asset.statistics. Use a key of a non-administrator account. Nothing was uploaded."
            : null;
    }
}
