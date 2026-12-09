using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Submits the break-glass password through the real flow executor, the way the browser does: it reads the challenge, answers the identification
/// stage and answers the password stage. Reaching any stage after the password stage proves the password. A second factor is never answered,
/// because answering it would spend a printed static code. When the flow has no second factor and logs the account in, the session is ended again.
/// </summary>
internal sealed class AuthentikLoginProbe(SmokeClient client, AuthentikSmokeProbe flows, Uri origin, SmokeBreakGlass account, string password)
{
    private const int MaxSteps = 8;
    private readonly Dictionary<string, string> jar = new(StringComparer.Ordinal);
    private Uri? executor;
    private bool submitted;

    /// <summary>Runs the proof. A finding starts with <c>REJECTED</c> when Authentik answered about the credential and <c>UNPROVEN</c> when the check could not run.</summary>
    internal async Task<SmokeVerdict> Run(CancellationToken ct)
    {
        var (slug, finding) = await flows.Flow("/flows/-/default/authentication/", ct).ConfigureAwait(false);
        if (slug is null)
        {
            return SmokeVerdict.Fail(finding!);
        }

        executor = new Uri(origin, $"/api/v3/flows/executor/{slug}/?query=" + Uri.EscapeDataString("next=/"));
        var answer = await Call(executor, null, ct).ConfigureAwait(false);
        for (var step = 0; step < MaxSteps; step++)
        {
            var (verdict, next) = await Advance(answer, ct).ConfigureAwait(false);
            if (verdict is not null)
            {
                return verdict;
            }

            answer = next!;
        }

        return SmokeVerdict.Fail($"UNPROVEN: the authentication flow did not converge in {MaxSteps} steps");
    }

    private async Task<(SmokeVerdict? Verdict, SmokeAnswer? Next)> Advance(SmokeAnswer answer, CancellationToken ct)
    {
        if (answer.Status == 0)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: {account.User} was never authenticated: the flow executor gave {SmokeText.Status(0)}"), null);
        }

        if (answer.IsRedirect)
        {
            return await Redirected(answer, ct).ConfigureAwait(false);
        }

        if (answer.Status >= 300 || Challenge(answer.Body) is not { } challenge)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: the flow executor answered {SmokeText.Status(answer.Status)} with something that is not a challenge: {SmokeText.Excerpt(answer.Body, password)}"), null);
        }

        var component = challenge["component"]?.GetValue<string>() ?? string.Empty;
        if (Refusal(challenge, component) is { } refused)
        {
            return (SmokeVerdict.Fail(refused), null);
        }

        return submitted ? (await AfterPassword(component, ct).ConfigureAwait(false), null) : await Answer(component, challenge, ct).ConfigureAwait(false);
    }

    private async Task<(SmokeVerdict?, SmokeAnswer?)> Redirected(SmokeAnswer answer, CancellationToken ct)
    {
        var location = new Uri(executor ?? origin, answer.Location!);
        if (location.AbsolutePath.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal))
        {
            return (null, await Call(location, null, ct).ConfigureAwait(false));
        }

        if (!submitted)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: the flow left the executor for '{location}' before the password was ever submitted"), null);
        }

        return (await Finish($"{account.User} password accepted (flow completed, redirect to {location})", false, ct).ConfigureAwait(false), null);
    }

    private static JsonObject? Challenge(string body)
    {
        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Refusal(JsonObject challenge, string component)
    {
        if (challenge["response_errors"] is JsonObject { Count: > 0 } errors)
        {
            return $"REJECTED: authentik refused the {account.User} break-glass credential at the {(submitted ? "password" : "identification")} stage: {SmokeText.Excerpt(errors.ToJsonString(), password)}";
        }

        return component is "ak-stage-access-denied" or "ak-stage-flow-error"
            ? $"REJECTED: flow denied at {component}: {SmokeText.Excerpt(challenge["error_message"]?.ToString() ?? challenge.ToJsonString(), password)}"
            : null;
    }

    private async Task<SmokeVerdict> AfterPassword(string component, CancellationToken ct)
    {
        if (component == "ak-stage-password")
        {
            return SmokeVerdict.Fail($"REJECTED: authentik re-prompted for the {account.User} password instead of advancing; the declared password is not accepted");
        }

        return component == "xak-flow-redirect"
            ? await Finish($"{account.User} password accepted: logged in", true, ct).ConfigureAwait(false)
            : SmokeVerdict.Pass($"{account.User} password accepted: the flow advanced past the password stage to {component}, left unanswered (answering would consume a printed code)");
    }

    private async Task<(SmokeVerdict?, SmokeAnswer?)> Answer(string component, JsonObject challenge, CancellationToken ct)
    {
        JsonObject? payload = component switch
        {
            "ak-stage-identification" => new JsonObject { ["component"] = component, ["uid_field"] = account.User },
            "ak-stage-password" => new JsonObject { ["component"] = component, ["password"] = password },
            _ => null
        };
        if (payload is null)
        {
            return (SmokeVerdict.Fail($"UNPROVEN: unexpected stage '{SmokeText.Excerpt(component)}' before the password stage"), null);
        }

        if (component == "ak-stage-password" || challenge["password_fields"] is JsonValue { } fields && fields.TryGetValue<bool>(out var combined) && combined)
        {
            payload["password"] = password;
            submitted = true;
        }

        return (null, await Call(executor ?? origin, payload.ToJsonString(), ct).ConfigureAwait(false));
    }

    private async Task<SmokeVerdict> Finish(string accepted, bool verifyIdentity, CancellationToken ct)
    {
        var me = await Call(new Uri(origin, "/api/v3/core/users/me/"), null, ct).ConfigureAwait(false);
        var who = me.Status == 200 && Challenge(me.Body)?["user"] is JsonObject user ? user["username"]?.GetValue<string>() : null;
        var ended = await EndSession(ct).ConfigureAwait(false);
        if (verifyIdentity && who != account.User)
        {
            return SmokeVerdict.Fail($"REJECTED: the flow reported success but the session is '{SmokeText.Excerpt(who ?? string.Empty)}', not '{account.User}'{ended}");
        }

        return ended.Length == 0 ? SmokeVerdict.Pass($"{accepted}; the session it opened was ended again")
            : SmokeVerdict.Fail($"UNPROVEN: {accepted}, but the session it opened could not be shown to be ended{ended}");
    }

    /// <summary>Runs the default invalidation flow with the same cookies and checks that the session no longer identifies the account.</summary>
    /// <returns>An empty string when the session is gone, otherwise a sentence that says what remains.</returns>
    private async Task<string> EndSession(CancellationToken ct)
    {
        var (slug, _) = await flows.Flow("/flows/-/default/invalidation/", ct).ConfigureAwait(false);
        if (slug is not null)
        {
            await Call(new Uri(origin, $"/api/v3/flows/executor/{slug}/?query=" + Uri.EscapeDataString("next=/")), null, ct).ConfigureAwait(false);
        }

        var after = await Call(new Uri(origin, "/api/v3/core/users/me/"), null, ct).ConfigureAwait(false);
        return after.Status == 200 ? "; the session is still valid, end it in the admin interface" : string.Empty;
    }

    private async Task<SmokeAnswer> Call(Uri url, string? json, CancellationToken ct)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["Accept"] = "application/json" };
        if (jar.Count > 0)
        {
            headers["Cookie"] = string.Join("; ", jar.Select(static pair => $"{pair.Key}={pair.Value}"));
        }

        if (json is not null)
        {
            headers["X-authentik-CSRF"] = jar.GetValueOrDefault("authentik_csrf", string.Empty);
        }

        var answer = json is null
            ? await client.Get(url, headers, ct).ConfigureAwait(false)
            : await client.Post(url, new StringContent(json, Encoding.UTF8, "application/json"), headers, ct).ConfigureAwait(false);
        foreach (var cookie in answer.Cookies)
        {
            var parts = cookie.Split('=', 2);
            if (parts.Length == 2 && parts[1].Length > 0)
            {
                jar[parts[0]] = parts[1];
            }
            else
            {
                jar.Remove(parts[0]);
            }
        }

        return answer;
    }
}
