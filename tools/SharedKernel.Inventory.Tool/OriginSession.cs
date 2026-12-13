using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// One origin, one cookie jar and no redirect: every request of a signed-in check goes through here, so that a credential, a cookie or a token can only ever be sent to the declared
/// origin, and a flow that bounces somewhere else is reported instead of followed.
/// </summary>
/// <param name="client">The single-request client with a deadline per request.</param>
/// <param name="origin">The declared origin; no request leaves it.</param>
internal sealed class OriginSession(SmokeClient client, Uri origin)
{
    private readonly Dictionary<string, string> jar = new(StringComparer.Ordinal);

    /// <summary>Gets the declared origin.</summary>
    internal Uri Origin => origin;

    /// <summary>Gets the value of a cookie that the server set, or an empty string.</summary>
    internal string Cookie(string name) => jar.GetValueOrDefault(name, string.Empty);

    /// <summary>Resolves a path or a location against the origin and refuses anything that leaves it.</summary>
    /// <exception cref="RecoveryRefusal">The target is on another scheme, host or port, or carries credentials or a fragment.</exception>
    internal Uri Resolve(string pathOrLocation)
        => Uri.TryCreate(origin, pathOrLocation, out var url) && url.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority) && url.UserInfo.Length == 0 && url.Fragment.Length == 0
            ? url : throw new RecoveryRefusal("A request would have left the declared origin.");

    /// <summary>Reads where a redirect or a flow challenge points, which may be another origin because the check never requests it.</summary>
    /// <param name="location">The location as the server gave it.</param>
    internal Uri Target(string location) => new(origin, location);

    /// <summary>Returns whether a target is on the declared origin.</summary>
    /// <param name="target">The target.</param>
    internal bool IsOwn(Uri target) => target.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority);

    /// <summary>Sends a GET with the jar's cookies.</summary>
    internal async Task<SmokeAnswer> Get(string pathOrLocation, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
        => Keep(await client.Get(Resolve(pathOrLocation), With(headers, false), ct).ConfigureAwait(false));

    /// <summary>Sends a JSON POST with the jar's cookies and the flow's CSRF token.</summary>
    internal async Task<SmokeAnswer> PostJson(string pathOrLocation, string json, CancellationToken ct)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return Keep(await client.Post(Resolve(pathOrLocation), content, With(null, true), ct).ConfigureAwait(false));
    }

    /// <summary>Sends a form POST without the jar's cookies, as a back-channel client does.</summary>
    internal async Task<SmokeAnswer> PostForm(string pathOrLocation, IEnumerable<KeyValuePair<string, string>> form, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(form);
        return Keep(await client.Post(Resolve(pathOrLocation), content, headers, ct).ConfigureAwait(false));
    }

    private Dictionary<string, string> With(IReadOnlyDictionary<string, string>? extra, bool json)
    {
        var headers = new Dictionary<string, string>(extra ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        headers.TryAdd("Accept", "application/json");
        if (jar.Count > 0)
        {
            headers["Cookie"] = string.Join("; ", jar.Select(static pair => $"{pair.Key}={pair.Value}"));
        }

        if (json)
        {
            headers["X-authentik-CSRF"] = Cookie("authentik_csrf");
        }

        return headers;
    }

    private SmokeAnswer Keep(SmokeAnswer answer)
    {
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
