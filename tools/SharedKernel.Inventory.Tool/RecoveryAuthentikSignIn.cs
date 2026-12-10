using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Signs an existing test identity in through the real flow executor, the way a browser does: identification, password and the enrolled authenticator. It enrolls no device,
/// consumes no printed code and answers no other stage. The one-time code is computed only after the next time step has begun, because a code that an earlier run spent is refused as
/// a replay, and the flow of a recovered instance must not read as broken because it was checked twice in half a minute.
/// </summary>
internal sealed partial class RecoveryAuthentikSignIn(RecoverySession session, RecoveryAuthentikSite site, string password, string totpSecret, Func<DateTimeOffset> clock, Func<TimeSpan, CancellationToken, Task> delay)
{
    private const int MaxSteps = 20;

    /// <summary>Runs the sign-in and requires the session to identify the identity.</summary>
    /// <returns>A passing verdict, or a failing one that starts with <c>REJECTED</c> when the service answered about the credential and <c>UNPROVEN</c> when the check could not run.</returns>
    internal async Task<SmokeVerdict> Run(CancellationToken ct)
    {
        var slug = await FlowSlug("/flows/-/default/authentication/", ct).ConfigureAwait(false);
        if (slug is null)
        {
            return SmokeVerdict.Fail("UNPROVEN: the default authentication flow could not be resolved from the redirect of /flows/-/default/authentication/");
        }

        var executor = $"/api/v3/flows/executor/{slug}/?query=next%3D%252F";
        var answer = await session.Get(executor, null, ct).ConfigureAwait(false);
        var proven = new Proven();
        for (var step = 0; step < MaxSteps; step++)
        {
            var (verdict, next) = await Advance(answer, executor, proven, ct).ConfigureAwait(false);
            if (verdict is not null)
            {
                return verdict;
            }

            answer = next!;
        }

        return SmokeVerdict.Fail($"UNPROVEN: the authentication flow did not converge in {MaxSteps} steps");
    }

    /// <summary>Which credentials the flow has asked for so far.</summary>
    private sealed class Proven
    {
        internal bool Password { get; set; }

        internal bool Mfa { get; set; }
    }

    private async Task<(SmokeVerdict? Verdict, SmokeAnswer? Next)> Advance(SmokeAnswer answer, string executor, Proven proven, CancellationToken ct)
    {
        if (answer.Status == 0)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: the flow executor gave {SmokeText.Status(0)}"), null);
        }

        if (answer.IsRedirect)
        {
            return answer.Location is { } next && session.Resolve(next.AbsoluteUri).AbsolutePath.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal)
                ? (null, await session.Get(next.AbsoluteUri, null, ct).ConfigureAwait(false))
                : (await Finish(proven.Password, proven.Mfa, ct).ConfigureAwait(false), null);
        }

        if (answer.Status != 200 || Challenge(answer.Body) is not { } challenge)
        {
            return (SmokeVerdict.Fail($"REJECTED: the flow executor answered {SmokeText.Status(answer.Status)}, not a challenge"), null);
        }

        if (challenge["response_errors"] is JsonObject { Count: > 0 })
        {
            return (SmokeVerdict.Fail($"REJECTED: authentik refused the {site.Username} credential in the flow ({(proven.Mfa ? "second factor" : proven.Password ? "password" : "identification")} stage)"), null);
        }

        var component = challenge["component"]?.GetValue<string>() ?? string.Empty;
        if (component == "xak-flow-redirect")
        {
            return (await Finish(proven.Password, proven.Mfa, ct).ConfigureAwait(false), null);
        }

        if (await Payload(component, challenge, ct).ConfigureAwait(false) is not { } payload)
        {
            return (SmokeVerdict.Fail($"REJECTED: the flow asks for '{SmokeText.Excerpt(component)}', a stage this check never answers: it enrolls no device, grants nothing and spends no printed code"), null);
        }

        proven.Password |= payload.ContainsKey("password");
        proven.Mfa |= payload.ContainsKey("code");
        return (null, await session.PostJson(executor, payload.ToJsonString(), ct).ConfigureAwait(false));
    }

    private async Task<SmokeVerdict> Finish(bool passwordSent, bool mfaSent, CancellationToken ct)
    {
        if (!passwordSent || !mfaSent)
        {
            return SmokeVerdict.Fail($"REJECTED: the flow completed without {(passwordSent ? "asking for the second factor" : "a password")}, so the identity's {(passwordSent ? "authenticator" : "password")} was never proven");
        }

        var me = await session.Get("/api/v3/core/users/me/", null, ct).ConfigureAwait(false);
        if (me.Status == 0)
        {
            return SmokeVerdict.Fail($"UNPROVEN: the session identity could not be read: {SmokeText.Status(0)}");
        }

        var who = me.Status == 200 && Challenge(me.Body)?["user"] is JsonObject user ? user["username"]?.GetValue<string>() : null;
        return who == site.Username
            ? SmokeVerdict.Pass($"{site.Username} signed in with password and authenticator code; the session identifies it")
            : SmokeVerdict.Fail($"REJECTED: the flow completed but the session identifies '{SmokeText.Excerpt(who ?? string.Empty)}', not '{site.Username}'");
    }

    private async Task<JsonObject?> Payload(string component, JsonObject challenge, CancellationToken ct)
    {
        var payload = new JsonObject { ["component"] = component };
        switch (component)
        {
            case "ak-stage-identification":
                payload["uid_field"] = site.Username;
                if (challenge["password_fields"] is JsonValue { } combined && combined.TryGetValue<bool>(out var both) && both)
                {
                    payload["password"] = password;
                }

                return payload;
            case "ak-stage-password":
                payload["password"] = password;
                return payload;
            case "ak-stage-authenticator-validate":
                await delay(RecoveryTotp.UntilFreshStep(clock()), ct).ConfigureAwait(false);
                payload["code"] = RecoveryTotp.Code(totpSecret, clock());
                return payload;
            default:
                return null;
        }
    }

    /// <summary>Resolves the live flow slug from the redirect of a default path.</summary>
    internal async Task<string?> FlowSlug(string path, CancellationToken ct)
    {
        var answer = await session.Get(path, null, ct).ConfigureAwait(false);
        return answer.IsRedirect && answer.Location is { } location && FlowPath().Match(session.Resolve(location.AbsoluteUri).AbsolutePath) is { Success: true } match ? match.Groups[1].Value : null;
    }

    private static JsonObject? Challenge(string body)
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

    [GeneratedRegex("^/if/flow/([a-zA-Z0-9_-]+)/$", RegexOptions.None, 1000)]
    private static partial Regex FlowPath();
}
