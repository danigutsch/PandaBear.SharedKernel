using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads one existing vault item through a recovered Vaultwarden with the test account's personal API key. It proves that the account signs in, that the item exists, is the account's own
/// and not deleted, that its name, notes and key are encrypted strings of the right shape, and that its attachment is served with the digest that was recorded. It decrypts nothing: the
/// derivation of the master key from the password is Argon2id, which the platform cryptography does not provide, and the API key needs no master key. Nothing it reads is printed.
/// </summary>
/// <param name="session">The session on the declared origin.</param>
/// <param name="site">The declared section.</param>
/// <param name="apiKey">The account's personal API key secret.</param>
internal sealed class RecoveryVaultwardenVerifier(RecoverySession session, RecoveryVaultwardenSite site, string apiKey)
{
    private const string Device = "inventory-recovery-verification";

    /// <summary>Runs every proof, stopping at the first that fails because each depends on the one before.</summary>
    internal async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
    {
        try
        {
            var form = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = "client_credentials",
                ["scope"] = "api",
                ["client_id"] = "user." + site.UserId,
                ["client_secret"] = apiKey,
                ["deviceType"] = "21",
                ["deviceIdentifier"] = Device,
                ["deviceName"] = Device
            };
            var login = await session.PostForm("/identity/connect/token", form, null, ct).ConfigureAwait(false);
            if (login.Status != 200 || Object(login.Body)?["access_token"]?.GetValue<string>() is not { Length: > 0 } token)
            {
                return [Failed(login.Status, "the test account's API key was not accepted")];
            }

            var headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = "Bearer " + token };
            var profile = await session.Get("/api/accounts/profile", headers, ct).ConfigureAwait(false);
            if (profile.Status != 200 || !string.Equals(Object(profile.Body)?["email"]?.GetValue<string>(), site.Email, StringComparison.OrdinalIgnoreCase))
            {
                return [SmokeVerdict.Pass("the test account's API key was accepted"), Failed(profile.Status, "the signed-in profile is not the declared account")];
            }

            var verdicts = new List<SmokeVerdict> { SmokeVerdict.Pass("the test account signed in and is the declared account") };
            var cipher = await session.Get("/api/ciphers/" + site.CipherId, headers, ct).ConfigureAwait(false);
            verdicts.Add(Cipher(cipher));
            if (verdicts[^1].Passed)
            {
                verdicts.Add(await Attachment(Object(cipher.Body)!, headers, ct).ConfigureAwait(false));
            }

            return verdicts;
        }
        catch (Exception ex) when (ex is RecoveryRefusal or InvalidOperationException or FormatException or JsonException or KeyNotFoundException)
        {
            return [SmokeVerdict.Fail("UNPROVEN: " + (ex is RecoveryRefusal ? ex.Message : "an answer did not have the shape that a vault answer must have"))];
        }
    }

    private SmokeVerdict Cipher(SmokeAnswer answer)
    {
        if (answer.Status != 200 || Object(answer.Body) is not { } item)
        {
            return Failed(answer.Status, "the declared vault item is not served");
        }

        if (item["id"]?.GetValue<string>() != site.CipherId || item["organizationId"] is not null || item["deletedDate"] is not null)
        {
            return SmokeVerdict.Fail("REJECTED: the served item is not the account's own live item that was declared: its id differs, it belongs to an organization or it is in the trash");
        }

        var key = item["key"]?.GetValue<string>();
        return RecoveryEncString.IsWellFormed(item["notes"]?.GetValue<string>()) && RecoveryEncString.IsWellFormed(item["name"]?.GetValue<string>()) && (key is null || RecoveryEncString.IsWellFormed(key))
            ? SmokeVerdict.Pass("the declared vault item exists and its name and notes are well-formed encrypted strings (nothing was decrypted)")
            : SmokeVerdict.Fail("REJECTED: the declared vault item exists, but its name, notes or key is not a well-formed encrypted string: the restore left it empty or damaged");
    }

    private async Task<SmokeVerdict> Attachment(JsonObject item, Dictionary<string, string> headers, CancellationToken ct)
    {
        var matches = (item["attachments"] as JsonArray ?? []).OfType<JsonObject>().Where(attachment => attachment["id"]?.GetValue<string>() == site.AttachmentId).ToArray();
        if (matches is not [var attachment] || attachment["url"]?.GetValue<string>() is not { } url)
        {
            return SmokeVerdict.Fail("REJECTED: the declared attachment is not listed exactly once on the item");
        }

        // The address that the server lists names the domain it was configured with, which is the published name and not necessarily the origin that is declared here. Only its path
        // and token are used, against the declared origin, so no request goes anywhere else.
        var listed = new Uri(url, UriKind.RelativeOrAbsolute);
        var path = listed.IsAbsoluteUri ? listed.PathAndQuery : url;
        if (!path.StartsWith($"/attachments/{site.CipherId}/{site.AttachmentId}", StringComparison.Ordinal))
        {
            return SmokeVerdict.Fail("REJECTED: the declared attachment is listed with an address that is not its own download path");
        }

        var answer = await session.Get(path, headers, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return Failed(answer.Status, "the declared attachment is not served");
        }

        if (answer.Raw is not { } bytes)
        {
            return SmokeVerdict.Fail("UNPROVEN: the declared attachment is larger than the 1 MiB that this check reads, so its digest was not compared");
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(digest), System.Text.Encoding.ASCII.GetBytes(site.AttachmentSha256))
            ? SmokeVerdict.Pass("the declared attachment is served, and its encrypted bytes have the recorded digest")
            : SmokeVerdict.Fail("REJECTED: the declared attachment is served with other bytes than were recorded");
    }

    private static JsonObject? Object(string body)
    {
        JsonObject? parsed = null;
        try
        {
            parsed = JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            // A body that is not JSON is not an object; parsed stays null.
        }

        return parsed;
    }

    private static SmokeVerdict Failed(int status, string what)
        => SmokeVerdict.Fail(status == 0 ? $"UNPROVEN: {what}: {SmokeText.Status(0)}" : $"REJECTED: {what} ({SmokeText.Status(status)})");
}
