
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
internal sealed class RecoveryAuthentikVerifier(OriginSession session, RecoveryAuthentikSite site, string password, string totpSecret, string clientSecret, Func<DateTimeOffset> clock, Func<TimeSpan, CancellationToken, Task> delay)
{
    /// <summary>Runs every proof, stopping at the first that fails because each depends on the one before, and always ends the session.</summary>
    internal async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
        => await new AuthentikFlowSignIn(session, site.Username, password, Code).Run(SignedIn, ct).ConfigureAwait(false);

    /// <summary>Computes the one-time code only after the next time step has begun, because a code that an earlier run spent is refused as a replay, and the flow of a recovered
    /// instance must not read as broken because it was checked twice in half a minute.</summary>
    private async Task<string> Code(CancellationToken ct)
    {
        await delay(RecoveryTotp.UntilFreshStep(clock()), ct).ConfigureAwait(false);
        return RecoveryTotp.Code(totpSecret, clock());
    }

    private async Task<IReadOnlyList<SmokeVerdict>> SignedIn(CancellationToken ct)
    {
        var exchange = await new RecoveryAuthentikOidc(session, site, clientSecret, clock).Run(ct).ConfigureAwait(false);
        return site.ForwardAuth is { } protectedHost && exchange.All(static verdict => verdict.Passed)
            ? [.. exchange, await ForwardAuth(protectedHost, ct).ConfigureAwait(false)]
            : exchange;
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
}
