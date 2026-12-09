using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The half of the Forgejo check that depends on the identity provider: its discovery document and the OIDC client credential.</summary>
internal sealed class ForgejoOidcProbe(SmokeClient client, Uri forge)
{
    /// <summary>
    /// Asks the provider's token endpoint to exchange a deliberately invalid code. The provider authenticates the client before it looks at the code, so
    /// <c>invalid_grant</c> proves the client id and secret and <c>invalid_client</c> is the failure that a person sees as a broken sign-in. The request
    /// can never issue a token. The secret is sent only to the declared provider origin.
    /// </summary>
    internal async Task<SmokeVerdict> Credential(ForgejoSmokeOidc oidc, string secret, CancellationToken ct)
    {
        var url = new Uri(oidc.Provider, "/application/o/token/");
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "authorization_code",
            ["code"] = "deliberately-invalid",
            ["client_id"] = oidc.ClientId,
            ["client_secret"] = secret,
            ["redirect_uri"] = new Uri(forge, $"/user/oauth2/{oidc.Source}/callback").AbsoluteUri
        });
        var answer = await client.Post(url, form, null, ct).ConfigureAwait(false);
        if (answer.Status == 0)
        {
            return SmokeVerdict.Fail($"UNPROVEN: the OIDC credential was never tested: {url}: {SmokeText.Status(0)}");
        }

        var error = Error(answer.Body);
        return error switch
        {
            "invalid_grant" => SmokeVerdict.Pass($"the {oidc.ClientId} OIDC client credential is accepted by the provider (only the deliberately invalid code was refused)"),
            "invalid_client" => SmokeVerdict.Fail($"REJECTED: the provider refused the {oidc.ClientId} OIDC client credential (invalid_client); this is the error a person sees as a failed sign-in. "
                + "Both sides hold a copy of the client secret, the provider's application and Forgejo's authentication source, and they disagree"),
            _ when answer.Status == 200 => SmokeVerdict.Fail("UNPROVEN: the provider issued a token for a deliberately invalid code, so this probe is not measuring what it claims"),
            _ => SmokeVerdict.Fail($"UNPROVEN: the token endpoint answered {SmokeText.Status(answer.Status)} with error '{SmokeText.Excerpt(error)}', which says nothing about the client credential")
        };
    }

    private static string Error(string body)
    {
        try
        {
            return JsonNode.Parse(body) is JsonObject node && node["error"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;
        }
        catch (System.Text.Json.JsonException)
        {
            return string.Empty;
        }
    }
}
