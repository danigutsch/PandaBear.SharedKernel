using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>The unauthenticated, nonredirecting checks of an Authentik instance: health, the login flow, forward authentication and the authorization request.</summary>
internal sealed partial class AuthentikSmokeProbe(SmokeClient client, Uri origin)
{
    /// <summary>Reads a health endpoint. Only 200 and 204 are healthy; a redirect, an error page or no answer is not.</summary>
    internal async Task<SmokeVerdict> Health(string path, CancellationToken ct)
    {
        var url = new Uri(origin, path);
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        return answer.Status is 200 or 204
            ? SmokeVerdict.Pass($"{url} -> {answer.Status}")
            : SmokeVerdict.Fail($"{url}: {SmokeText.Status(answer.Status)}, expected 200 or 204. An unreachable provider, a redirect or an ingress error page is not healthy");
    }

    /// <summary>Resolves the brand's live authentication flow from the redirect of the default path, never from a hard-coded slug.</summary>
    /// <returns>The flow slug and a finding that is <see langword="null"/> when the slug was resolved.</returns>
    internal async Task<(string? Slug, string? Finding)> Flow(string path, CancellationToken ct)
    {
        var answer = await client.Get(new Uri(origin, path), null, ct).ConfigureAwait(false);
        var match = answer.Location is { } location && answer.IsRedirect && Uri.TryCreate(origin, location, out var target)
            && target.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority) ? FlowPath().Match(target.AbsolutePath) : Match.Empty;
        return match.Success
            ? (match.Groups[1].Value, null)
            : (null, $"UNPROVEN: cannot resolve the default flow at {path} (answered {SmokeText.Status(answer.Status)}, Location {answer.Location})");
    }

    /// <summary>Proves that the login flow page itself serves, so that a redirect that leads nowhere or an error page is not read as a working login.</summary>
    internal async Task<SmokeVerdict> LoginFlow(CancellationToken ct)
    {
        var (slug, finding) = await Flow("/flows/-/default/authentication/", ct).ConfigureAwait(false);
        if (slug is null)
        {
            return SmokeVerdict.Fail(finding!);
        }

        var url = new Uri(origin, $"/if/flow/{slug}/");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        return answer.Status == 200
            ? SmokeVerdict.Pass($"{url} -> 200 (login flow {slug})")
            : SmokeVerdict.Fail($"{url}: the login flow answered {SmokeText.Status(answer.Status)}, expected 200");
    }

    /// <summary>Requires an anonymous request to a protected host to be bounced to the authorization endpoint, never to reach its upstream.</summary>
    internal async Task<SmokeVerdict> ForwardAuth(Uri host, CancellationToken ct)
    {
        var answer = await client.Get(host, null, ct).ConfigureAwait(false);
        var prefix = new Uri(origin, "/application/o/authorize/").AbsoluteUri;
        return answer.Status == 302 && answer.Location is { } location && Uri.TryCreate(host, location, out var target) && target.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal)
            ? SmokeVerdict.Pass($"{host} -> 302 to {origin} authorize")
            : SmokeVerdict.Fail($"{host}: an anonymous request got {SmokeText.Status(answer.Status)} {answer.Location}, expected a 302 to {prefix}");
    }

    /// <summary>
    /// Issues one real <c>response_type=code</c> authorization request and judges the answer without following it. The request stops at the redirect; no credential
    /// is submitted and nothing is created. A redirect that carries an <c>error</c>, in the query or in the fragment, fails.
    /// </summary>
    internal async Task<SmokeVerdict> Authorize(AuthentikApplication application, CancellationToken ct)
    {
        var state = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var url = new Uri(origin, "/application/o/authorize/?response_type=code&scope=openid&client_id=" + Uri.EscapeDataString(application.ClientId)
            + "&redirect_uri=" + Uri.EscapeDataString(application.RedirectUri.AbsoluteUri) + "&state=" + state);
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        var name = application.Slug;
        if (answer.Status == 0)
        {
            return SmokeVerdict.Fail($"UNPROVEN: {name} authorize never answered: {SmokeText.Status(0)}");
        }

        if (AuthentikAuthorization.Accepted(origin, application.RedirectUri, (HttpStatusCode)answer.Status, answer.Location, state))
        {
            return SmokeVerdict.Pass($"{name} authorize -> {answer.Status} {(answer.Location!.AbsolutePath.StartsWith("/if/flow/", StringComparison.Ordinal) ? "to the login flow" : "to its redirect_uri with a code")}");
        }

        return SmokeVerdict.Fail(Rejected(name, answer));
    }

    private string Rejected(string name, SmokeAnswer answer)
    {
        if (!answer.IsRedirect || answer.Location is null)
        {
            return $"REJECTED: {name} authorize answered {SmokeText.Status(answer.Status)}, not a redirect to the login flow: {SmokeText.Excerpt(answer.Body)}";
        }

        var target = Uri.TryCreate(origin, answer.Location, out var resolved) ? resolved : origin;
        var parameters = AuthentikAuthorization.Parameters(target.Query);
        foreach (var pair in AuthentikAuthorization.Parameters(target.Fragment))
        {
            parameters[pair.Key] = pair.Value;
        }

        return parameters.TryGetValue("error", out var error)
            ? $"REJECTED: {name} authorize refused with {SmokeText.Excerpt(error)} ({SmokeText.Excerpt(parameters.GetValueOrDefault("error_description", string.Empty).Replace('+', ' '))}); the provider did not accept the client, redirect URI or grant types"
            : $"REJECTED: {name} authorize redirected somewhere unexpected: {SmokeText.Excerpt(answer.Location.OriginalString)}";
    }

    [GeneratedRegex("^/if/flow/([^/]+)/$", RegexOptions.None, 1000)]
    private static partial Regex FlowPath();
}
