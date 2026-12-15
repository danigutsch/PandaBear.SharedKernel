using Microsoft.AspNetCore.Http;

namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>
/// The cultures an application serves different cached responses for, and the rewrite that gives each of them one cache key.
/// The application states the cultures; this type has no built-in list.
/// </summary>
public sealed class HttpCacheCultures
{
    private readonly Dictionary<string, string> canonicalByAlias;

    /// <summary>Initializes the supported cultures.</summary>
    /// <param name="supportedCultures">
    /// The canonical culture names, such as <c>en-US</c> and <c>pt-BR</c>, in order of preference. A request may state a culture in any
    /// case (<c>EN-us</c>) or by its language alone (<c>en</c>); a bare language means the first listed culture of that language.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="supportedCultures" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The list is empty, or a culture is blank or listed twice (ignoring case).</exception>
    public HttpCacheCultures(IEnumerable<string> supportedCultures)
    {
        ArgumentNullException.ThrowIfNull(supportedCultures);

        canonicalByAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var any = false;
        foreach (var culture in supportedCultures)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(culture);
            var canonical = culture.Trim();
            if (!canonicalByAlias.TryAdd(canonical, canonical))
            {
                throw new ArgumentException($"The culture '{canonical}' is listed twice.", nameof(supportedCultures));
            }

            var separator = canonical.IndexOf('-', StringComparison.Ordinal);
            if (separator > 0)
            {
                canonicalByAlias.TryAdd(canonical[..separator], canonical);
            }

            any = true;
        }

        if (!any)
        {
            throw new ArgumentException("At least one culture is required.", nameof(supportedCultures));
        }
    }

    /// <summary>Normalizes a culture or language alias to its canonical cache-key value.</summary>
    /// <param name="culture">The culture or language alias to normalize.</param>
    /// <returns>The canonical culture value, or <see langword="null" /> when unsupported.</returns>
    public string? Normalize(string? culture) =>
        culture is not null && canonicalByAlias.TryGetValue(culture.Trim(), out var canonical) ? canonical : null;

    /// <summary>
    /// Rewrites the culture of the request query to its canonical value, so each supported culture has one cache key and every
    /// unsupported culture shares one.
    /// </summary>
    /// <remarks>
    /// The culture parameter decides whenever it has a value: an unsupported value is written as
    /// <paramref name="invalidCultureValue" /> (or removed when that is <see langword="null" />) and is never replaced by the language
    /// parameter, so a request cannot ask for one culture and be cached as another. The optional language parameter is an alias that
    /// counts only when the culture parameter is absent or blank. It is always removed, so it creates no cache key of its own.
    /// All other parameters keep their order and values.
    /// </remarks>
    /// <param name="httpContext">The request context whose query string is normalized.</param>
    /// <param name="cultureQueryKey">The canonical culture query-string key.</param>
    /// <param name="languageQueryKey">The alternate language query-string key, or <see langword="null" /> when the application accepts only the culture key.</param>
    /// <param name="invalidCultureValue">The cache-key value used when an explicit culture is unsupported, or <see langword="null" /> to drop it.</param>
    /// <exception cref="ArgumentException"><paramref name="cultureQueryKey" /> or <paramref name="languageQueryKey" /> is empty or white-space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="httpContext" /> or <paramref name="cultureQueryKey" /> is <see langword="null" />.</exception>
    public void NormalizeQueryAliases(
        HttpContext httpContext,
        string cultureQueryKey,
        string? languageQueryKey = null,
        string? invalidCultureValue = null)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(cultureQueryKey);
        if (languageQueryKey is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(languageQueryKey);
        }

        var query = httpContext.Request.Query;
        var hasLanguageKey = languageQueryKey is not null && query.ContainsKey(languageQueryKey);
        if (!query.ContainsKey(cultureQueryKey) && !hasLanguageKey)
        {
            return;
        }

        var rawCulture = query.TryGetValue(cultureQueryKey, out var cultureValue) ? cultureValue.ToString() : null;
        var rawLanguage = hasLanguageKey && query.TryGetValue(languageQueryKey!, out var languageValue) ? languageValue.ToString() : null;
        var requested = string.IsNullOrWhiteSpace(rawCulture) ? rawLanguage : rawCulture;

        var rewritten = new List<KeyValuePair<string, string?>>();
        foreach (var (key, values) in query)
        {
            if (key.Equals(cultureQueryKey, StringComparison.OrdinalIgnoreCase)
                || (languageQueryKey is not null && key.Equals(languageQueryKey, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            foreach (var value in values)
            {
                rewritten.Add(new KeyValuePair<string, string?>(key, value));
            }
        }

        if (!string.IsNullOrWhiteSpace(requested))
        {
            var canonical = Normalize(requested) ?? invalidCultureValue;
            if (canonical is not null)
            {
                rewritten.Add(new KeyValuePair<string, string?>(cultureQueryKey, canonical));
            }
        }

        httpContext.Request.QueryString = QueryString.Create(rewritten);
    }
}
