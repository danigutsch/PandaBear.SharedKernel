using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Proves that a provider's OpenID discovery document is the declared provider's, not merely that something answers.</summary>
internal static class SmokeDiscovery
{
    /// <summary>
    /// Reads the discovery document of an application. It must answer 200 without a redirect, be a JSON object whose <c>issuer</c> equals the declared issuer,
    /// and name the authorization endpoint, the token endpoint and the signing key set on the declared origin.
    /// </summary>
    /// <param name="client">The client that sends the request.</param>
    /// <param name="origin">The declared provider origin.</param>
    /// <param name="slug">The application slug.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task<SmokeVerdict> Check(SmokeClient client, Uri origin, string slug, CancellationToken ct)
    {
        var issuer = new Uri(origin, "/application/o/" + slug + "/");
        var url = new Uri(issuer, ".well-known/openid-configuration");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return SmokeVerdict.Fail($"{url}: discovery answered {SmokeText.Status(answer.Status)}, not 200. An unreachable provider, a redirect or an error page is not a discovery document");
        }

        try
        {
            using var document = JsonDocument.Parse(answer.Body);
            var actual = document.RootElement.GetProperty("issuer").GetString();
            if (actual != issuer.AbsoluteUri)
            {
                return SmokeVerdict.Fail($"{url}: issuer is '{SmokeText.Excerpt(actual ?? string.Empty)}', not the declared '{issuer}'");
            }

            return AuthentikReadback.DiscoveryMatches(document.RootElement, origin, slug)
                ? SmokeVerdict.Pass($"{url} issuer={actual}")
                : SmokeVerdict.Fail($"{url}: the authorization endpoint, token endpoint or signing keys are not on the declared origin '{origin}'");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return SmokeVerdict.Fail($"{url}: the answer is not an OpenID discovery document with an issuer and the required endpoints");
        }
    }
}
