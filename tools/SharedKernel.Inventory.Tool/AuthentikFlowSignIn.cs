using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Signs an existing account in through the real flow executor, the way a browser does, and always ends the session that it opened. It answers the identification and password
/// stages, each at most once, and the authenticator stage only when the check holds the authenticator. Every other stage is left unanswered, so it enrolls no device, grants
/// nothing and spends no printed code.
/// </summary>
/// <param name="session">The session on the declared origin.</param>
/// <param name="user">The account name.</param>
/// <param name="password">The account's password.</param>
/// <param name="secondFactor">Computes the current authenticator code, which the flow must then ask for; or <see langword="null"/> to leave a second factor unanswered, which
/// proves the password alone.</param>
internal sealed class AuthentikFlowSignIn(OriginSession session, string user, string password, Func<CancellationToken, Task<string>>? secondFactor = null)
{
    private const int MaxSteps = 20;
    private const string Identification = "ak-stage-identification";
    private const string PasswordStage = "ak-stage-password";
    private const string AuthenticatorStage = "ak-stage-authenticator-validate";
    private readonly HashSet<string> sent = new(StringComparer.Ordinal);

    /// <summary>Signs in, runs the proofs that need the signed-in session when that passed, and ends the session.</summary>
    /// <param name="signedIn">The proofs that need the session, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The verdicts in order. A failing one starts with <c>REJECTED</c> when the service answered about the credential and <c>UNPROVEN</c> when the check could not run.</returns>
    internal async Task<IReadOnlyList<SmokeVerdict>> Run(Func<CancellationToken, Task<IReadOnlyList<SmokeVerdict>>>? signedIn, CancellationToken ct)
    {
        var verdicts = new List<SmokeVerdict>();
        try
        {
            var sign = await SignIn(ct).ConfigureAwait(false);
            verdicts.Add(sign);
            if (sign.Passed && signedIn is not null)
            {
                verdicts.AddRange(await signedIn(ct).ConfigureAwait(false));
            }
        }
        catch (Exception ex) when (ex is RecoveryRefusal or InvalidOperationException or FormatException or JsonException or KeyNotFoundException)
        {
            verdicts.Add(SmokeVerdict.Fail("UNPROVEN: " + (ex is RecoveryRefusal ? ex.Message : "an answer did not have the shape that the flow, the discovery document or a token must have")));
        }

        if (session.Cookie("authentik_session").Length > 0)
        {
            verdicts.Add(await End(ct).ConfigureAwait(false));
        }

        return verdicts;
    }

    private async Task<SmokeVerdict> SignIn(CancellationToken ct)
    {
        const string start = "/flows/-/default/authentication/";
        if (await FlowSlug(start, ct).ConfigureAwait(false) is not { } slug)
        {
            return SmokeVerdict.Fail($"UNPROVEN: the default authentication flow could not be resolved from the redirect of {start}");
        }

        var executor = AuthentikFlowPath.Executor(slug);
        var answer = await session.Get(executor, null, ct).ConfigureAwait(false);
        for (var step = 0; step < MaxSteps; step++)
        {
            var (verdict, next) = await Advance(answer, executor, ct).ConfigureAwait(false);
            if (verdict is not null)
            {
                return verdict;
            }

            answer = next!;
        }

        return SmokeVerdict.Fail($"UNPROVEN: the authentication flow did not converge in {MaxSteps} steps");
    }

    private async Task<(SmokeVerdict? Verdict, SmokeAnswer? Next)> Advance(SmokeAnswer answer, string executor, CancellationToken ct)
    {
        if (answer.Status == 0)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: {user} was not signed in: the flow executor gave {SmokeText.Status(0)}"), null);
        }

        if (answer.IsRedirect)
        {
            return answer.Location is { } next && AuthentikFlowPath.IsExecutor(session.Resolve(next.AbsoluteUri))
                ? (null, await session.Get(next.AbsoluteUri, null, ct).ConfigureAwait(false))
                : (await Finish(ct).ConfigureAwait(false), null);
        }

        if (answer.Status != 200 || answer.Json() is not { } challenge)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: the flow executor answered {SmokeText.Status(answer.Status)}, not a challenge"), null);
        }

        var component = challenge["component"]?.GetValue<string>() ?? string.Empty;
        if (Refusal(challenge, component) is { } refused)
        {
            return (SmokeVerdict.Fail(refused), null);
        }

        if (component == "xak-flow-redirect")
        {
            return (await Finish(ct).ConfigureAwait(false), null);
        }

        if (await Payload(component, challenge, ct).ConfigureAwait(false) is { } payload)
        {
            return (null, await session.PostJson(executor, payload.ToJsonString(), ct).ConfigureAwait(false));
        }

        return (secondFactor is null && sent.Contains("password") && component.StartsWith("ak-stage-", StringComparison.Ordinal)
            ? SmokeVerdict.Pass($"{user} password accepted: the flow advanced past the password stage to {SmokeText.Excerpt(component)}, left unanswered (answering would consume a printed code)")
            : SmokeVerdict.Fail($"REJECTED: the flow asks for '{SmokeText.Excerpt(component)}', a stage this check never answers: it enrolls no device, grants nothing and spends no printed code"), null);
    }

    private string? Refusal(JsonObject challenge, string component)
    {
        if (challenge["response_errors"] is JsonObject { Count: > 0 })
        {
            return $"REJECTED: authentik refused the {user} credential in the flow ({(sent.Contains("code") ? "second factor" : sent.Contains("password") ? "password" : "identification")} stage)";
        }

        return component switch
        {
            "ak-stage-access-denied" or "ak-stage-flow-error" => $"REJECTED: the flow was denied at {component}",
            PasswordStage when sent.Contains("password") => $"REJECTED: authentik asked for the {user} password again instead of advancing; the declared password is not accepted",
            Identification when sent.Contains("uid_field") => $"UNPROVEN: authentik asked for the account again instead of advancing past {user}",
            _ => null
        };
    }

    private async Task<JsonObject?> Payload(string component, JsonObject challenge, CancellationToken ct)
    {
        var payload = new JsonObject { ["component"] = component };
        switch (component)
        {
            case Identification:
                payload["uid_field"] = user;
                if (challenge["password_fields"] is JsonValue { } combined && combined.TryGetValue<bool>(out var both) && both)
                {
                    payload["password"] = password;
                }

                break;
            case PasswordStage:
                payload["password"] = password;
                break;
            case AuthenticatorStage when secondFactor is not null:
                payload["code"] = await secondFactor(ct).ConfigureAwait(false);
                break;
            default:
                return null;
        }

        sent.UnionWith(payload.Select(static field => field.Key));
        return payload;
    }

    private async Task<SmokeVerdict> Finish(CancellationToken ct)
    {
        if (!sent.Contains("password") || (secondFactor is not null && !sent.Contains("code")))
        {
            return SmokeVerdict.Fail("REJECTED: the flow completed without " + (sent.Contains("password")
                ? "asking for the second factor, so the identity's authenticator was never proven"
                : "a password, so the identity's password was never proven"));
        }

        var me = await session.Get("/api/v3/core/users/me/", null, ct).ConfigureAwait(false);
        if (me.Status == 0)
        {
            return SmokeVerdict.Fail($"UNPROVEN: the session identity could not be read: {SmokeText.Status(0)}");
        }

        var who = me.Status == 200 && me.Json()?["user"] is JsonObject account ? account["username"]?.GetValue<string>() : null;
        return who == user
            ? SmokeVerdict.Pass($"{user} signed in with password{(secondFactor is null ? string.Empty : " and authenticator code")}; the session identifies it")
            : SmokeVerdict.Fail($"REJECTED: the flow completed but the session identifies '{SmokeText.Excerpt(who ?? string.Empty)}', not '{user}'");
    }

    /// <summary>Runs the default invalidation flow with the session's cookies and requires the session to stop identifying the user.</summary>
    private async Task<SmokeVerdict> End(CancellationToken ct)
    {
        try
        {
            if (await FlowSlug("/flows/-/default/invalidation/", ct).ConfigureAwait(false) is { } slug)
            {
                await session.Get(AuthentikFlowPath.Executor(slug), null, ct).ConfigureAwait(false);
            }

            var after = await session.Get("/api/v3/core/users/me/", null, ct).ConfigureAwait(false);
            return after.Status switch
            {
                0 => SmokeVerdict.Fail($"UNPROVEN: whether the session that this check opened was ended could not be read: {SmokeText.Status(0)}"),
                200 => SmokeVerdict.Fail("UNPROVEN: the session that this check opened is still valid; end it in the admin interface"),
                _ => SmokeVerdict.Pass("the session that this check opened was ended")
            };
        }
        catch (RecoveryRefusal ex)
        {
            return SmokeVerdict.Fail("UNPROVEN: " + ex.Message);
        }
    }

    /// <summary>Resolves the live flow slug from the redirect of a default path.</summary>
    private async Task<string?> FlowSlug(string path, CancellationToken ct)
    {
        var answer = await session.Get(path, null, ct).ConfigureAwait(false);
        return answer.IsRedirect && answer.Location is { } location ? AuthentikFlowPath.Slug(session.Resolve(location.AbsoluteUri)) : null;
    }
}
