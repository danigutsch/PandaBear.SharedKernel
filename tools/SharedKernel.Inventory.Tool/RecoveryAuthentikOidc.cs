using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The confidential-client code exchange of an application, performed as the signed-in identity: discovery, an authorization request that must end in a code returned to the exact
/// registered callback with the original state, the token request with the client secret, the claims of the ID token that bind it to this request, and the user-info read that binds
/// the access token to the same subject. An implicit-consent provider flow is executed with GET requests only; a consent or enrollment challenge is refused, never granted.
/// </summary>
internal sealed partial class RecoveryAuthentikOidc(RecoverySession session, RecoveryAuthentikSite site, string clientSecret, Func<DateTimeOffset> clock)
{
    /// <summary>Runs the exchange.</summary>
    /// <exception cref="RecoveryRefusal">A request would leave the declared origin, or the provider flow gave no answer.</exception>
    /// <returns>One verdict per proof, ending at the first that fails, because each depends on the one before.</returns>
    internal async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
    {
        var application = site.Application;
        var discovery = await session.Get($"/application/o/{application.Slug}/.well-known/openid-configuration", null, ct).ConfigureAwait(false);
        var document = Object(discovery.Body);
        var issuer = document?["issuer"]?.GetValue<string>();
        if (discovery.Status != 200 || issuer is null || !Uri.TryCreate(issuer, UriKind.Absolute, out var issuerUri) || issuerUri.Scheme != session.Origin.Scheme || issuerUri.Authority != session.Origin.Authority
            || document?["token_endpoint"]?.GetValue<string>() != new Uri(session.Origin, "/application/o/token/").AbsoluteUri)
        {
            return [Failed(discovery.Status, "the discovery document is not this origin's, with its own issuer and token endpoint")];
        }

        var verdicts = new List<SmokeVerdict> { SmokeVerdict.Pass($"discovery of {application.Slug}: issuer and token endpoint are this origin's") };
        var state = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var code = await AuthorizationCode(state, nonce, ct).ConfigureAwait(false);
        if (code.Verdict is not null)
        {
            verdicts.Add(code.Verdict);
            return verdicts;
        }

        verdicts.Add(SmokeVerdict.Pass($"{application.Slug} authorization: a code was returned to the registered callback with the original state"));
        verdicts.AddRange(await Tokens(code.Code!, nonce, issuer, ct).ConfigureAwait(false));
        return verdicts;
    }

    private async Task<(string? Code, SmokeVerdict? Verdict)> AuthorizationCode(string state, string nonce, CancellationToken ct)
    {
        var application = site.Application;
        var parameters = new List<KeyValuePair<string, string>>
        {
            new("response_type", "code"), new("client_id", application.ClientId), new("redirect_uri", application.RedirectUri.AbsoluteUri), new("scope", "openid profile email"), new("state", state), new("nonce", nonce)
        };
        var query = string.Join('&', parameters.Select(static pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        var answer = await session.Get("/application/o/authorize/?" + query, null, ct).ConfigureAwait(false);
        if (answer.Status is not (302 or 303) || answer.Location is null)
        {
            return (null, Failed(answer.Status, $"{application.Slug} authorization did not redirect"));
        }

        var location = answer.Location;
        if (session.IsOwn(location) && FlowPath().Match(location.AbsolutePath) is { Success: true } flow)
        {
            var slug = flow.Groups[1].Value;
            var resolved = await Flow($"/api/v3/flows/executor/{slug}/?query=" + Uri.EscapeDataString(query), ct).ConfigureAwait(false);
            if (resolved is null)
            {
                return (null, SmokeVerdict.Fail($"REJECTED: the provider flow of {application.Slug} asks for consent, enrollment or another step that this check never grants"));
            }

            location = resolved;
        }

        var found = AuthentikAuthorization.Parameters(location.Query);
        var callback = location.GetLeftPart(UriPartial.Path);
        return callback == application.RedirectUri.AbsoluteUri && location.Fragment.Length == 0 && found.GetValueOrDefault("state") == state && !found.ContainsKey("error") && found.GetValueOrDefault("code") is { Length: > 0 } code
            ? (code, null)
            : (null, SmokeVerdict.Fail($"REJECTED: {application.Slug} authorization did not end in a code at the registered callback with the original state{(found.TryGetValue("error", out var error) ? $" ({SmokeText.Excerpt(error)})" : string.Empty)}"));
    }

    private async Task<Uri?> Flow(string executor, CancellationToken ct)
    {
        for (var step = 0; step < 10; step++)
        {
            var answer = await session.Get(executor, null, ct).ConfigureAwait(false);
            if (answer.Status == 0)
            {
                throw new RecoveryRefusal($"the provider flow of {site.Application.Slug} gave {SmokeText.Status(0)}");
            }

            if (answer.Status is 302 or 303 && answer.Location is { } next)
            {
                var target = session.Target(next.AbsoluteUri);
                if (session.IsOwn(target) && target.AbsolutePath.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal))
                {
                    executor = target.PathAndQuery;
                    continue;
                }

                return target;
            }

            var challenge = answer.Status == 200 ? Object(answer.Body) : null;
            return challenge?["component"]?.GetValue<string>() == "xak-flow-redirect" && challenge["response_errors"] is not JsonObject { Count: > 0 } && challenge["to"]?.GetValue<string>() is { } to ? session.Target(to) : null;
        }

        return null;
    }

    private async Task<IReadOnlyList<SmokeVerdict>> Tokens(string code, string nonce, string issuer, CancellationToken ct)
    {
        var application = site.Application;
        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = application.RedirectUri.AbsoluteUri,
            ["client_id"] = application.ClientId,
            ["client_secret"] = clientSecret
        };
        var answer = await session.PostForm("/application/o/token/", form, null, ct).ConfigureAwait(false);
        var tokens = answer.Status == 200 ? Object(answer.Body) : null;
        if (tokens?["access_token"]?.GetValue<string>() is not { Length: > 0 } access || tokens["id_token"]?.GetValue<string>() is not { Length: > 0 } id)
        {
            return [Failed(answer.Status, $"the token request of {application.ClientId} issued no access token and ID token")];
        }

        // Validation of the issuer by the direct, TLS-protected token request is the option OIDC Core 3.1.3.7 step 6 gives; the claims below bind the token to this request.
        var claims = RecoveryIdToken.BoundClaims(id, nonce, issuer, application.ClientId, clock());
        if (claims is null)
        {
            return [SmokeVerdict.Fail($"REJECTED: the ID token of {application.ClientId} is not bound to this request: its nonce, expiry, audience, authorized party or issuer differ")];
        }

        var info = await session.Get("/application/o/userinfo/", new Dictionary<string, string> { ["Authorization"] = "Bearer " + access }, ct).ConfigureAwait(false);
        var who = info.Status == 200 ? Object(info.Body) : null;
        return [SmokeVerdict.Pass($"token exchange: {application.ClientId} received an access token and an ID token bound to this request"),
            who?["preferred_username"]?.GetValue<string>() == site.Username && who["sub"]?.GetValue<string>() is { Length: > 0 } sub && sub == claims["sub"]?.GetValue<string>()
                ? SmokeVerdict.Pass($"user info: the access token names {site.Username} and the same subject as the ID token")
                : Failed(info.Status, "the user-info answer does not name the signed-in identity and the ID token's subject")];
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

    [GeneratedRegex("^/if/flow/([a-zA-Z0-9_-]+)/$", RegexOptions.None, 1000)]
    private static partial Regex FlowPath();
}
