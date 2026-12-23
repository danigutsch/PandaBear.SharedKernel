using System.Net.Http.Headers;
using SharedKernel.Privacy;

namespace SharedKernel.Testing.Web;

/// <summary>Assertions that tie a test site's responses to its privacy catalog.</summary>
public static class PrivacyAssertions
{
    private const string SetCookieHeader = "Set-Cookie";

    /// <summary>Verifies that every cookie the response sets is covered by the privacy catalog.</summary>
    /// <param name="response">The response of the site under test.</param>
    /// <param name="catalog">The catalog of the site's declarations.</param>
    /// <exception cref="ArgumentNullException"><paramref name="response"/> or <paramref name="catalog"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// A cookie is not covered. The message names the cookie, never its value, so a failing test log does not leak a session.
    /// </exception>
    public static void AllCookiesDeclared(HttpResponseMessage response, PrivacyCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(catalog);

        var undeclared = CookieNames(response.Headers).Where(name => catalog.Covers(name) is null).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (undeclared.Length > 0)
        {
            throw new InvalidOperationException($"The response sets cookies that no privacy declaration covers: {string.Join(", ", undeclared.Select(static name => $"'{name}'"))}.");
        }
    }

    private static IEnumerable<string> CookieNames(HttpResponseHeaders headers)
    {
        if (!headers.TryGetValues(SetCookieHeader, out var setCookies))
        {
            yield break;
        }

        foreach (var setCookie in setCookies)
        {
            var end = setCookie.IndexOf('=', StringComparison.Ordinal);
            var name = (end < 0 ? setCookie : setCookie[..end]).Trim();
            if (name.Length > 0)
            {
                yield return Uri.UnescapeDataString(name);
            }
        }
    }
}
