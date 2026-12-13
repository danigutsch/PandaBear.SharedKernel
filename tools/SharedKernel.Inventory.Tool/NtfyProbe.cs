using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Proves, by reads alone, who a credential is and what it may read, and that anonymous visitors may not read a topic.</summary>
internal sealed class NtfyProbe(NtfyApi api, IReadOnlyDictionary<string, Uri> servers)
{
    /// <summary>Reads <c>/v1/account</c>: the credential must authenticate as the declared user, with the ordinary user role.</summary>
    /// <param name="server">The declared server name.</param>
    /// <param name="user">The declared user name.</param>
    /// <param name="password">The password; it never appears in a finding.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Why the identity is not the declared one or is not proven; null when proven.</returns>
    internal async Task<SmokeVerdict?> Identity(string server, string user, string password, CancellationToken ct)
    {
        var where = $"{user} @ {server}";
        var answer = await api.Get(servers[server], "/v1/account", (user, password), ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return Unanswered(answer.Status, $"{where}: /v1/account");
        }

        if (answer.Body is null)
        {
            return SmokeVerdict.Unproven($"{where}: /v1/account -> the answer is not an ntfy account document");
        }

        // /v1/account is not behind authentication: an anonymous visitor gets a 200 as the user "*" (older servers: no user name), so "200" alone proves nothing.
        var actual = Member(answer.Body, "username") is { } name and not "*" ? name : "(anonymous)";
        if (!string.Equals(actual, user, StringComparison.Ordinal))
        {
            return SmokeVerdict.Fail($"{where}: the credential authenticates as '{actual}', not '{user}', so it is somebody else's identity");
        }

        var role = Member(answer.Body, "role");
        return role == "user" ? null : SmokeVerdict.Fail($"{where}: role is '{role}', not 'user'; an ntfy admin bypasses the ACL entirely, so this identity could publish");
    }

    /// <summary>Reads <c>/&lt;topic&gt;/auth</c>, which only authorizes a read and runs nothing else.</summary>
    /// <param name="server">The declared server name.</param>
    /// <param name="user">The declared user name.</param>
    /// <param name="password">The password; it never appears in a finding.</param>
    /// <param name="topic">The topic the user must read.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Why the user cannot read the topic or why that is not proven; null when proven.</returns>
    internal async Task<SmokeVerdict?> Read(string server, string user, string password, string topic, CancellationToken ct)
    {
        var answer = await api.Get(servers[server], $"/{topic}/auth", (user, password), ct).ConfigureAwait(false);
        if (answer.Status != 200)
        {
            return Unanswered(answer.Status, $"{user} @ {server}: cannot read {topic}");
        }

        return answer.Body?["success"] is JsonValue { } success && success.TryGetValue<bool>(out var ok) && ok
            ? null
            : SmokeVerdict.Unproven($"{user} @ {server}: cannot read {topic} -> the answer is not an ntfy authorization document");
    }

    /// <summary>Reads <c>/&lt;topic&gt;/auth</c> with no credential: an anonymous visitor must be refused.</summary>
    /// <param name="server">The declared server name.</param>
    /// <param name="topic">The topic that must not be anonymously readable.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Why an anonymous visitor is not refused or why that is not proven; null when proven.</returns>
    internal async Task<SmokeVerdict?> Anonymous(string server, string topic, CancellationToken ct)
    {
        var answer = await api.Get(servers[server], $"/{topic}/auth", null, ct).ConfigureAwait(false);
        return answer.Status switch
        {
            401 or 403 => null,
            200 => SmokeVerdict.Fail($"anonymous @ {server}: can read {topic}; default access is not deny-all, so the topic is open to everyone who can reach the server"),
            _ => SmokeVerdict.Unproven($"anonymous @ {server}: refusal of {topic} is not proven -> {Explain(answer.Status)}")
        };
    }

    private static string? Member(JsonObject body, string name)
        => body[name] is JsonValue { } value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;

    // Only a refusal says something about the account; any other status leaves the question open.
    private static SmokeVerdict Unanswered(int status, string what)
        => status is 401 or 403 ? SmokeVerdict.Fail($"{what} -> {Explain(status)}") : SmokeVerdict.Unproven($"{what} -> {Explain(status)}");

    private static string Explain(int status) => status switch
    {
        0 => "unreachable: no answer within the deadline, or the connection failed. A dead ingress is not a healthy server",
        401 => "401 unauthorized: the user does not exist or the credential is rejected. ntfy answers both the same way, and a device that changed its own password lands here too",
        403 => "403 forbidden: authenticated, but without a read grant on the topic, so this device is enrolled and receives nothing",
        429 => "429: ntfy is rate-limiting authentication failures, so the answer is UNKNOWN, not OK. Wait for the limit to drain and re-run",
        _ => string.Create(CultureInfo.InvariantCulture, $"HTTP {status}")
    };
}
