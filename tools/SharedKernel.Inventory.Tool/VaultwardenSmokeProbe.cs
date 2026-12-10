using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The checks of a Vaultwarden deployment that a person depends on and that fail without a symptom on the server: that it is alive, that the vault cannot be
/// framed while the two-step prompt still can, that the security keys still bind, that single sign-on is on and that registration is closed.
/// </summary>
internal sealed class VaultwardenSmokeProbe(SmokeClient client, Uri origin)
{
    /// <summary>Vaultwarden serves the two-step prompt from here and deliberately strips its own framing headers off it; any <c>*connector.html</c> would do.</summary>
    private const string Connector = "/webauthn-connector.html";

    /// <summary>Reads <c>/alive</c>. Only 200 is alive; a redirect, an error page or no answer is not.</summary>
    internal async Task<SmokeVerdict> Alive(CancellationToken ct)
    {
        var url = new Uri(origin, "/alive");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        return answer.Status switch
        {
            200 => SmokeVerdict.Pass($"{url} -> 200"),
            0 => SmokeVerdict.Fail($"UNPROVEN: {url}: {SmokeText.Status(0)}"),
            _ => SmokeVerdict.Fail($"REJECTED: {url}: {SmokeText.Status(answer.Status)}, expected 200. A redirect or an ingress error page is not a live vault")
        };
    }

    /// <summary>
    /// The wall: everything but the two-step iframe must answer <c>X-Frame-Options: DENY</c>. A scoped exemption needs both readings or it is just a hole: an
    /// adversarial review deleted the header from the ingress, left the matcher in place, and every other check stayed green with the vault unprotected.
    /// </summary>
    internal async Task<SmokeVerdict> ClickjackingGuard(CancellationToken ct)
    {
        var url = new Uri(origin, "/");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return SmokeVerdict.Fail($"UNPROVEN: {url} answered {SmokeText.Status(answer.Status)}, expected 200: the clickjacking guard could not be checked, and the headers of an error page prove nothing about the vault");
        }

        return answer.Header("X-Frame-Options")?.Trim().Equals("DENY", StringComparison.OrdinalIgnoreCase) == true
            ? SmokeVerdict.Pass($"{url} answers X-Frame-Options: DENY")
            : SmokeVerdict.Fail($"REJECTED: {url} answers {Shown(answer.Header("X-Frame-Options"))}, so the vault is framable. Only *connector.html is meant to be exempt (the two-step iframe); every other path must DENY. "
                + "Check the matcher and the header block of the ingress that fronts Vaultwarden.");
    }

    /// <summary>
    /// The hole: nothing may have re-added a framing guard to the two-step iframe. The web vault opens the WebAuthn and Duo prompt in a same-origin iframe on
    /// <c>*connector.html</c>, and a proxy that puts <c>X-Frame-Options: DENY</c> back makes the two-step screen load forever with no error anywhere; only this
    /// header read shows it.
    /// </summary>
    internal async Task<SmokeVerdict> ConnectorIsFramable(CancellationToken ct)
    {
        var url = new Uri(origin, Connector);
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return SmokeVerdict.Fail($"UNPROVEN: {url} answered {SmokeText.Status(answer.Status)}, expected 200: the two-step iframe could not be checked");
        }

        var value = answer.Header("X-Frame-Options")?.Trim();
        return value is null || value.Equals("SAMEORIGIN", StringComparison.OrdinalIgnoreCase)
            ? SmokeVerdict.Pass($"{Connector} is framable: the two-step prompt can load")
            : SmokeVerdict.Fail($"REJECTED: {url} answers X-Frame-Options: {SmokeText.Excerpt(value)}. The two-step login prompt is a same-origin iframe on this page, so the browser refuses to load it and the login screen hangs "
                + "forever with no error (the server logs only '2FA token not provided'). Vaultwarden strips this header here on purpose; something in front of it is putting it back.");
    }

    /// <summary>
    /// Compares the host that the server builds the WebAuthn <c>rp_id</c> from with the one the security keys were enrolled against. A domain move invalidates every
    /// key without a server-side symptom: the assertion fails inside the browser and never comes back.
    /// </summary>
    internal async Task<SmokeVerdict> RpId(string anchor, CancellationToken ct)
    {
        var url = new Uri(origin, "/api/config");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status != 200 || Member(answer.Body, "environment", "vault") is not { } vault || !Uri.TryCreate(vault, UriKind.Absolute, out var live))
        {
            return SmokeVerdict.Fail($"UNPROVEN: {url}: {SmokeText.Status(answer.Status)}, no environment.vault in the answer: the WebAuthn rp_id could not be read");
        }

        return live.Host == anchor
            ? SmokeVerdict.Pass($"WebAuthn rp_id {anchor}: the registered security keys still bind")
            : SmokeVerdict.Fail($"REJECTED: WebAuthn rp_id moved: the server serves '{SmokeText.Excerpt(live.Host)}', the security keys were enrolled against '{anchor}'. The browser refuses to prompt and the login screen hangs on "
                + "'verify your identity' forever while the server logs only '2FA token not provided'. Sign in with another two-step method, re-enroll every key from the live host, then declare the live host.");
    }

    /// <summary>
    /// Requires <c>/identity/sso/prevalidate</c> to issue a token. A vault whose <c>/api/config</c> says nothing about single sign-on can still have it on, because that
    /// field is a Bitwarden-cloud artifact; the prevalidate answer is what the SSO button asks. The token is never printed.
    /// </summary>
    internal async Task<SmokeVerdict> SsoEnabled(CancellationToken ct)
    {
        var url = new Uri(origin, "/identity/sso/prevalidate");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        if (answer.Status is 0 or >= 500)
        {
            return SmokeVerdict.Fail($"UNPROVEN: {url}: {SmokeText.Status(answer.Status)}: a server or ingress failure says nothing about whether single sign-on is configured");
        }

        return answer.Status == 200 && Member(answer.Body, "token") is { Length: > 0 }
            ? SmokeVerdict.Pass($"{url} -> token issued (SSO on)")
            : SmokeVerdict.Fail($"REJECTED: {url}: {SmokeText.Status(answer.Status)} and no token: single sign-on is off or not configured ({SmokeText.Excerpt(Member(answer.Body, "message") ?? string.Empty)})");
    }

    /// <summary>
    /// Requires registration to be refused. Vaultwarden 1.37 no longer serves <c>/identity/accounts/register</c> for this question (it answers 404 whatever the setting says,
    /// so a probe of it passes or fails for the wrong reason); the registration entry point is <c>/identity/accounts/register/send-verification-email</c>, which answers 400 with
    /// "Registration not allowed" when signups are off and 200 with a verification token when they are on. The token is never read into a finding. When signups are on and
    /// the server sends mail, this one request asks it to mail the unroutable probe address.
    /// </summary>
    internal async Task<SmokeVerdict> RegistrationRefused(CancellationToken ct)
    {
        var url = new Uri(origin, "/identity/accounts/register/send-verification-email");
        using var content = new StringContent(new JsonObject { ["email"] = "smoke-probe@example.invalid", ["name"] = string.Empty, ["receiveMarketingEmails"] = false }.ToJsonString(), Encoding.UTF8, "application/json");
        var answer = await client.Post(url, content, null, ct).ConfigureAwait(false);
        if (answer.Status is >= 200 and < 300)
        {
            return SmokeVerdict.Fail($"REJECTED: self-registration is open: {url} accepted a registration request ({answer.Status}). Set SIGNUPS_ALLOWED=false");
        }

        if (answer.Status is 400 or 403 && answer.Body.Contains("not allowed", StringComparison.OrdinalIgnoreCase))
        {
            return SmokeVerdict.Pass("self-registration refused");
        }

        return SmokeVerdict.Fail($"UNPROVEN: {url}: {SmokeText.Status(answer.Status)}, not the refusal that signups are off, so registration was neither shown open nor shown closed");
    }

    private static string Shown(string? value) => value is null ? "no X-Frame-Options at all" : $"X-Frame-Options: {SmokeText.Excerpt(value)}";

    private static string? Member(string body, params string[] path)
    {
        try
        {
            var node = JsonNode.Parse(body);
            foreach (var name in path)
            {
                node = (node as JsonObject)?[name];
            }

            return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
