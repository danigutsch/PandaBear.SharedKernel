using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The unauthenticated checks of a Forgejo instance, plus the one authenticated read that proves the break-glass password.</summary>
internal sealed class ForgejoSmokeProbe(SmokeClient client, Uri origin)
{
    /// <summary>Reads <c>/api/healthz</c>. It must answer 200 with Forgejo's own JSON report; a 200 error page from an ingress is not health.</summary>
    internal async Task<SmokeVerdict> Health(CancellationToken ct)
    {
        var url = new Uri(origin, "/api/healthz");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return SmokeVerdict.Fail($"{url}: {SmokeText.Status(answer.Status)}, expected 200. An unreachable forge, a redirect or an error page is not healthy");
        }

        return Status(answer.Body) is "pass" or "warn"
            ? SmokeVerdict.Pass($"{url} -> 200")
            : SmokeVerdict.Fail($"{url}: 200, but the answer is not Forgejo's health report with a passing status");
    }

    /// <summary>
    /// Reads the sign-in page. It must answer 200 and offer the declared OpenID Connect source, and must not link local registration. The registration
    /// check is only made on a page that was served, so a failed fetch is never read as "no registration link".
    /// </summary>
    internal async Task<IReadOnlyList<SmokeVerdict>> SignIn(ForgejoSmokeOidc? oidc, CancellationToken ct)
    {
        var url = new Uri(origin, "/user/login");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return [SmokeVerdict.Fail($"{url}: {SmokeText.Status(answer.Status)}, expected 200; the sign-in page and the absence of registration are unproven")];
        }

        var verdicts = new List<SmokeVerdict>();
        if (oidc is not null)
        {
            verdicts.Add(answer.Body.Contains($"/user/oauth2/{oidc.Source}", StringComparison.Ordinal)
                ? SmokeVerdict.Pass($"sign-in page offers the {oidc.Source} OIDC source")
                : SmokeVerdict.Fail($"{url}: status 200, no {oidc.Source} source link"));
        }

        verdicts.Add(answer.Body.Contains("/user/sign_up", StringComparison.Ordinal)
            ? SmokeVerdict.Fail("sign-in page still links local registration")
            : SmokeVerdict.Pass("no local registration link on the sign-in page"));
        return verdicts;
    }

    /// <summary>Requires an anonymous request to <c>/metrics</c> to be refused with 401; an anonymous 200 means the bearer token is empty.</summary>
    internal async Task<SmokeVerdict> Metrics(CancellationToken ct)
    {
        var url = new Uri(origin, "/metrics");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        return answer.Status switch
        {
            401 => SmokeVerdict.Pass($"{url} -> 401 (the metrics bearer is required)"),
            200 => SmokeVerdict.Fail($"{url}: an anonymous request got 200, expected 401; the forge serves its metrics to anyone, so the metrics token is empty"),
            _ => SmokeVerdict.Fail($"{url}: expected 401 on anonymous /metrics, got {SmokeText.Status(answer.Status)}")
        };
    }

    /// <summary>
    /// Authenticates the local account with HTTP Basic against <c>GET /api/v1/user</c>, a read that creates no token and no session. A 401 or 403 is a verdict about
    /// the credential; anything else, including a redirect, is unproven.
    /// </summary>
    internal async Task<SmokeVerdict> BreakGlass(SmokeBreakGlass account, string password, CancellationToken ct)
    {
        var headers = new Dictionary<string, string>(StringComparer.Ordinal) { ["Authorization"] = SmokeClient.Basic(account.User, password), ["Accept"] = "application/json" };
        var answer = await client.Get(new Uri(origin, "/api/v1/user"), headers, ct).ConfigureAwait(false);
        if (answer.Status is 401 or 403)
        {
            return SmokeVerdict.Fail($"REJECTED: Forgejo refused HTTP Basic as {account.User} (HTTP {answer.Status}). Read it two ways, check both: (1) the break-glass password is no longer the live one, "
                + $"or (2) 2FA got enabled on {account.User}; Forgejo rejects Basic authentication on 2FA accounts, which breaks the administrative lanes that use it");
        }

        if (answer.Status != 200)
        {
            return SmokeVerdict.Fail($"UNPROVEN: the {account.User} login was never tested: {SmokeText.Status(answer.Status)}");
        }

        var login = Member(answer.Body, "login");
        return login == account.User
            ? SmokeVerdict.Pass($"{account.User} break-glass password authenticates (/api/v1/user -> {login}); Basic authentication accepted, so 2FA is off on it")
            : SmokeVerdict.Fail($"REJECTED: /api/v1/user authenticated as '{SmokeText.Excerpt(login ?? string.Empty)}', expected '{account.User}'");
    }

    private static string? Status(string body) => Member(body, "status");

    private static string? Member(string body, string name)
    {
        try
        {
            return JsonNode.Parse(body) is JsonObject node && node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
