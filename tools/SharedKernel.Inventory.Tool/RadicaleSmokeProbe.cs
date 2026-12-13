using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>The requests of the Radicale smoke check. Every status other than the expected one is a failure, and a missing answer is never a pass.</summary>
internal sealed class RadicaleSmokeProbe(SmokeClient client, RadicaleSmokeSite site)
{
    private static readonly int[] Redirects = [301, 302, 307, 308];

    /// <summary>
    /// An anonymous request for the shared collection must be refused. It is a collection path, not <c>/</c>: Radicale redirects the root to its web UI before any rights check, so only a
    /// collection proves that authentication is on, and a 401 cannot be an unmatched virtual host's empty 200.
    /// </summary>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeVerdict> Anonymous(CancellationToken ct)
    {
        var url = new Uri(site.Origin, "/" + site.Shared[0] + "/");
        var answer = await client.Get(url, null, ct).ConfigureAwait(false);
        return answer.Status switch
        {
            401 => SmokeVerdict.Pass($"{url} -> 401 anonymously"),
            200 => SmokeVerdict.Fail($"{url} answered 200 anonymously - auth is off"),
            0 => SmokeVerdict.Unproven($"{url}: {SmokeText.Status(0)}"),
            _ => SmokeVerdict.Fail($"{url}: unexpected {answer.Status.ToString(CultureInfo.InvariantCulture)}"),
        };
    }

    /// <summary>The well-known CalDAV address must redirect to <c>/</c>, so that discovery is Radicale's own answer; a proxy-side rewrite is the classic way to break a client setup.</summary>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeVerdict> Discovery(CancellationToken ct)
    {
        var answer = await client.Get(new Uri(site.Origin, "/.well-known/caldav"), null, ct).ConfigureAwait(false);
        var target = answer.Location?.AbsoluteUri ?? string.Empty;
        return Redirects.Contains(answer.Status) && target.EndsWith('/', StringComparison.Ordinal)
            ? SmokeVerdict.Pass($"/.well-known/caldav -> {answer.Status.ToString(CultureInfo.InvariantCulture)} {target} (Radicale's own answer)")
            : answer.Status == 0
                ? SmokeVerdict.Unproven($"/.well-known/caldav: {SmokeText.Status(0)}")
                : SmokeVerdict.Fail($"/.well-known/caldav: {SmokeText.Status(answer.Status)} {SmokeText.Excerpt(target)}");
    }

    /// <summary>Lists the collection paths that one account must be able to read: its home, each collection that the configuration lane renders in it, the linked shared collection and the shared collection itself.</summary>
    /// <param name="user">The account name.</param>
    internal IEnumerable<string> Paths(string user)
        => new[] { $"/{Seg(user)}/" }.Concat(site.Collections.Select(name => $"/{Seg(user)}/{name}/")).Append($"/{Seg(user)}/{site.Link}/").Append("/" + string.Join('/', site.Shared) + "/");

    /// <summary>Sends a depth-zero PROPFIND as one account; 207 proves that the account's password verifies and that its rights cover the path.</summary>
    /// <param name="path">The collection path.</param>
    /// <param name="account">The account.</param>
    /// <param name="password">The password; it is sent and never printed.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<(SmokeVerdict Verdict, bool Answered)> PropFind(string path, RadicaleSmokeAccount account, string password, CancellationToken ct)
    {
        var answer = await client.PropFind(new Uri(site.Origin, path), Auth(account, password), ct).ConfigureAwait(false);
        return answer.Status switch
        {
            207 => (SmokeVerdict.Pass($"PROPFIND {path} -> 207 as {account.User}"), true),
            0 => (SmokeVerdict.Unproven($"PROPFIND {path}: {SmokeText.Status(0)}"), false),
            _ => (SmokeVerdict.Fail($"PROPFIND {path} as {account.User}: {answer.Status.ToString(CultureInfo.InvariantCulture)} (207 expected)"), true),
        };
    }

    /// <summary>
    /// Reads the canary event through the account's link. A PROPFIND on the link only proves that a directory is there; reading the planted event is what proves that the link resolves into the shared
    /// collection, because a dangling link or an empty stub answers 207 too.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="password">The password; it is sent and never printed.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<SmokeVerdict> Canary(RadicaleSmokeAccount account, string password, CancellationToken ct)
    {
        var path = $"/{Seg(account.User)}/{site.Link}/{site.Canary}";
        var answer = await client.Get(new Uri(site.Origin, path), Auth(account, password), ct).ConfigureAwait(false);
        return answer.Status == 200
            ? SmokeVerdict.Pass($"GET {path} -> 200 as {account.User} (the link resolves to /{string.Join('/', site.Shared)})")
            : SmokeVerdict.Fail($"GET {path} as {account.User}: {SmokeText.Status(answer.Status)} (200 expected) - /{account.User}/{site.Link}/ does not resolve to /{string.Join('/', site.Shared)}, so the shared calendar is not discoverable from this person's one account");
    }

    private static string Seg(string user) => Uri.EscapeDataString(user);

    private static Dictionary<string, string> Auth(RadicaleSmokeAccount account, string password) => new() { ["Authorization"] = SmokeClient.Basic(account.User, password) };
}
