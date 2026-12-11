using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.BuildingBlocks;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Verifies the protected operator without sending its bearer credential to a discovered endpoint or a redirect.</summary>
internal static class AuthentikReadback
{
    /// <summary>Verifies the approved credential against the exact audience from the site declaration.</summary>
    internal static async Task<Result> Check(AuthentikService service, SecretBytes secret, CancellationToken token)
    {
        using var handler = OpenHandler();
        using var client = Open(handler);
        return await Check(client, service, secret, token).ConfigureAwait(false);
    }

    /// <summary>Checks a selected origin using a bounded client configured with redirects and cookies disabled.</summary>
    internal static async Task<Result> Check(HttpClient client, AuthentikService service, SecretBytes secret, CancellationToken token)
    {
        try
        {
            var bearer = secret.RevealUtf8();
            if (bearer.Length is < 1 or > 4096 || bearer.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.' or '~' or '+' or '/' or '=')))
            {
                return Result.Error("The operator token is invalid.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(service.ExternalUrl, "/api/v3/core/users/me/"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var response = await client.SendAsync(request, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return Result.Error("The identity provider refused the operator token.");
            }

            using var owner = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            var user = owner.RootElement.GetProperty("user");
            if (user.GetProperty("username").GetString() != service.Identity.AdminUsername || !user.GetProperty("is_superuser").GetBoolean())
            {
                return Result.Error("The protected operator identity did not match.");
            }

            foreach (var application in service.Identity.Applications)
            {
                if (!await CheckApplication(client, service.ExternalUrl, application, token).ConfigureAwait(false))
                {
                    return Result.Error("OIDC discovery or authorization for the declared client did not match.");
                }
            }

            return Result.Ok();
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(token) && exception is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or OperationCanceledException)
        {
            return Result.Error("The declared identity endpoints could not be verified.");
        }
    }

    private static async Task<bool> CheckApplication(HttpClient client, Uri origin, AuthentikApplication application, CancellationToken token)
    {
        var issuer = new Uri(origin, "/application/o/" + application.Slug + "/");
        using var discovery = await client.GetAsync(new Uri(issuer, ".well-known/openid-configuration"), token).ConfigureAwait(false);
        if (discovery.StatusCode != HttpStatusCode.OK)
        {
            return false;
        }

        using var json = JsonDocument.Parse(await discovery.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        var authorize = new Uri(origin, "/application/o/authorize/");
        if (!DiscoveryMatches(json.RootElement, origin, application.Slug))
        {
            return false;
        }

        var state = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var query = "?response_type=code&scope=openid&client_id=" + Uri.EscapeDataString(application.ClientId) + "&redirect_uri=" + Uri.EscapeDataString(application.RedirectUri.AbsoluteUri) + "&state=" + state;
        using var grant = await client.GetAsync(new Uri(authorize, query), token).ConfigureAwait(false);
        return AuthentikAuthorization.Accepted(origin, application.RedirectUri, grant.StatusCode, grant.Headers.Location, state);
    }

    /// <summary>Compares the provider, token endpoint and signing key set to the declared origin.</summary>
    internal static bool DiscoveryMatches(JsonElement metadata, Uri origin, string slug)
    {
        var issuer = new Uri(origin, "/application/o/" + slug + "/");
        return metadata.GetProperty("issuer").GetString() == issuer.AbsoluteUri
            && metadata.GetProperty("authorization_endpoint").GetString() == new Uri(origin, "/application/o/authorize/").AbsoluteUri
            && metadata.GetProperty("token_endpoint").GetString() == new Uri(origin, "/application/o/token/").AbsoluteUri
            && metadata.GetProperty("jwks_uri").GetString() == new Uri(issuer, "jwks/").AbsoluteUri;
    }

    /// <summary>Creates the bounded HTTP transport used for a protected operator observation.</summary>
    internal static HttpClient Open(HttpMessageHandler handler) =>
        new(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 512 * 1024 };

    /// <summary>Prevents credentials from following an HTTP redirect or being retained in a cookie.</summary>
    internal static HttpClientHandler OpenHandler() => new() { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };
}
