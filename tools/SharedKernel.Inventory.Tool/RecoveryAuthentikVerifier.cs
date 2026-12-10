using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads an existing test identity through a recovered Authentik: the password and enrolled authenticator through the real flow, the confidential-client code exchange of one application
/// and, when declared, the authenticated forward-authentication answer for one protected host. It creates, enrolls and grants nothing, and it ends the session it opened.
/// </summary>
/// <param name="session">The session on the declared origin.</param>
/// <param name="site">The declared section.</param>
/// <param name="password">The identity's password.</param>
/// <param name="totpSecret">The base32 secret of its enrolled authenticator.</param>
/// <param name="clientSecret">The application's client secret.</param>
/// <param name="clock">The current time.</param>
/// <param name="delay">Waits, so that a test does not.</param>
internal sealed class RecoveryAuthentikVerifier(RecoverySession session, RecoveryAuthentikSite site, string password, string totpSecret, string clientSecret, Func<DateTimeOffset> clock, Func<TimeSpan, CancellationToken, Task> delay)
{
    /// <summary>Runs every proof, stopping at the first that fails because each depends on the one before, and always ends the session.</summary>
    internal async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
    {
        var signIn = new RecoveryAuthentikSignIn(session, site, password, totpSecret, clock, delay);
        var verdicts = new List<SmokeVerdict>();
        try
        {
            var sign = await signIn.Run(ct).ConfigureAwait(false);
            verdicts.Add(sign);
            if (!sign.Passed)
            {
                return verdicts;
            }

            verdicts.AddRange(await new RecoveryAuthentikOidc(session, site, clientSecret, clock).Run(ct).ConfigureAwait(false));
            if (site.ForwardAuth is { } protectedHost && verdicts.All(static verdict => verdict.Passed))
            {
                verdicts.Add(await ForwardAuth(protectedHost, ct).ConfigureAwait(false));
            }
        }
        catch (Exception ex) when (ex is RecoveryRefusal or InvalidOperationException or FormatException or JsonException or KeyNotFoundException)
        {
            verdicts.Add(SmokeVerdict.Fail("UNPROVEN: " + (ex is RecoveryRefusal ? ex.Message : "an answer did not have the shape that the flow, the discovery document or a token must have")));
        }

        if (session.Cookie("authentik_session").Length > 0)
        {
            verdicts.Add(await End(signIn, ct).ConfigureAwait(false));
        }

        return verdicts;
    }

    private async Task<SmokeVerdict> ForwardAuth(Uri protectedHost, CancellationToken ct)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Forwarded-Uri"] = protectedHost.AbsoluteUri,
            ["X-Forwarded-Host"] = protectedHost.Authority,
            ["X-Forwarded-Proto"] = "https",
            ["X-Forwarded-Method"] = "GET"
        };
        var answer = await session.Get("/outpost.goauthentik.io/auth/caddy", headers, ct).ConfigureAwait(false);
        if (answer.Status == 0)
        {
            return SmokeVerdict.Fail($"UNPROVEN: forward authentication for {protectedHost}: {SmokeText.Status(0)}");
        }

        return answer.Status is >= 200 and < 300 && answer.Header("X-Authentik-Username") == site.Username
            ? SmokeVerdict.Pass($"forward authentication: {protectedHost} admits {site.Username}")
            : SmokeVerdict.Fail($"REJECTED: forward authentication for {protectedHost} answered {SmokeText.Status(answer.Status)}{(answer.Status is >= 200 and < 300 ? " but did not name the signed-in identity" : string.Empty)}");
    }

    /// <summary>Runs the default invalidation flow with the session's cookies and requires the session to stop identifying the user.</summary>
    private async Task<SmokeVerdict> End(RecoveryAuthentikSignIn signIn, CancellationToken ct)
    {
        try
        {
            if (await signIn.FlowSlug("/flows/-/default/invalidation/", ct).ConfigureAwait(false) is { } slug)
            {
                await session.Get($"/api/v3/flows/executor/{slug}/?query=next%3D%252F", null, ct).ConfigureAwait(false);
            }

            var after = await session.Get("/api/v3/core/users/me/", null, ct).ConfigureAwait(false);
            if (after.Status == 0)
            {
                return SmokeVerdict.Fail($"UNPROVEN: whether the session that this check opened was ended could not be read: {SmokeText.Status(0)}");
            }

            return after.Status == 200
                ? SmokeVerdict.Fail("UNPROVEN: the session that this check opened is still valid; end it in the admin interface")
                : SmokeVerdict.Pass("the session that this check opened was ended");
        }
        catch (RecoveryRefusal ex)
        {
            return SmokeVerdict.Fail("UNPROVEN: " + ex.Message);
        }
    }
}
