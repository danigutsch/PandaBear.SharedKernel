using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Privacy;

/// <summary>
/// The immutable aggregate of every <see cref="ProcessingDeclaration"/> of an application. A banner, a consent record, a policy page, a
/// cookie audit and the senders that wait for consent derive from it, so they cannot disagree about what the application does.
/// </summary>
public sealed class PrivacyCatalog
{
    private const int VersionLength = 16;

    /// <summary>Initializes the catalog.</summary>
    /// <param name="declarations">The declarations of every active feature.</param>
    /// <exception cref="ArgumentNullException"><paramref name="declarations"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Two declarations claim the same cookie name or overlapping cookie name prefixes; the message names the cookie and both features, never a cookie value.</exception>
    public PrivacyCatalog(IEnumerable<ProcessingDeclaration> declarations)
    {
        ArgumentNullException.ThrowIfNull(declarations);

        var canonical = declarations
            .Select(static declaration => declaration ?? throw new ArgumentNullException(nameof(declarations), "A declaration is null."))
            .Select(static declaration => (Declaration: declaration, Text: CanonicalText.Of(declaration)))
            .OrderBy(static item => item.Declaration.Feature, StringComparer.Ordinal)
            .ThenBy(static item => item.Text, StringComparer.Ordinal)
            .ToArray();
        Declarations = canonical.Select(static item => item.Declaration).ToArray();
        RejectOverlappingCookies(Declarations);
        CategoriesRequiringConsent = Declarations
            .Where(static declaration => declaration.RequiresConsent)
            .Select(static declaration => declaration.Category)
            .Distinct()
            .Order()
            .ToArray();
        Version = Hash(string.Concat(canonical.Select(static item => item.Text)));
    }

    /// <summary>Gets the declarations in a stable order that does not depend on the order they were registered in.</summary>
    public IReadOnlyList<ProcessingDeclaration> Declarations { get; }

    /// <summary>Gets the categories that at least one declaration needs consent for, in ascending order.</summary>
    public IReadOnlyList<ConsentCategory> CategoriesRequiringConsent { get; }

    /// <summary>Gets a value indicating whether any declaration needs the visitor's consent, so a banner is needed at all.</summary>
    public bool RequiresConsent => CategoriesRequiringConsent.Count > 0;

    /// <summary>
    /// Gets a version that is the same for the same declarations whatever their registration order, the machine and the culture, and
    /// that changes when any declaration does: 16 lowercase hexadecimal characters of a SHA-256 hash of a canonical text. A consent that
    /// records another version is stale.
    /// </summary>
    public string Version { get; }

    /// <summary>Finds the declaration that claims a cookie.</summary>
    /// <param name="cookieName">The cookie name, compared case-sensitively.</param>
    /// <returns>The declaration, or <see langword="null"/> when none claims the cookie.</returns>
    /// <exception cref="ArgumentException"><paramref name="cookieName"/> is blank.</exception>
    public ProcessingDeclaration? Covers(string cookieName) => Find(cookieName)?.Declaration;

    /// <summary>Finds the declaration of a cookie, with the cookie's own category.</summary>
    /// <param name="cookieName">The cookie name, compared case-sensitively.</param>
    /// <returns>The cookie declaration, or <see langword="null"/> when none claims the cookie.</returns>
    /// <exception cref="ArgumentException"><paramref name="cookieName"/> is blank.</exception>
    public CookieDeclaration? FindCookie(string cookieName) => Find(cookieName)?.Cookie;

    private (ProcessingDeclaration Declaration, CookieDeclaration Cookie)? Find(string cookieName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cookieName);

        foreach (var declaration in Declarations)
        {
            foreach (var cookie in declaration.Cookies)
            {
                if (cookie.Matches(cookieName))
                {
                    return (declaration, cookie);
                }
            }
        }

        return null;
    }

    private static void RejectOverlappingCookies(IReadOnlyList<ProcessingDeclaration> declarations)
    {
        var claims = declarations
            .SelectMany(static declaration => declaration.Cookies.Select(cookie => (Declaration: declaration, Cookie: cookie)))
            .ToArray();
        for (var first = 0; first < claims.Length; first++)
        {
            for (var second = first + 1; second < claims.Length; second++)
            {
                if (Overlaps(claims[first].Cookie, claims[second].Cookie))
                {
                    throw new InvalidOperationException(
                        $"The cookie '{claims[first].Cookie.Name}' of feature '{claims[first].Declaration.Feature}' overlaps the cookie '{claims[second].Cookie.Name}' of feature '{claims[second].Declaration.Feature}'; a cookie is declared by one feature.");
                }
            }
        }
    }

    private static bool Overlaps(CookieDeclaration left, CookieDeclaration right) =>
        left.Matches(right.Name) || right.Matches(left.Name);

    private static string Hash(string canonicalText) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalText)))[..VersionLength];

    private static class CanonicalText
    {
        public static string Of(ProcessingDeclaration declaration)
        {
            var text = new StringBuilder();
            Field(text, declaration.Feature);
            Field(text, declaration.Purpose);
            Field(text, declaration.Category.ToString());
            Field(text, declaration.RequiresConsent ? "consent" : "no-consent");
            Field(text, Period(declaration.Retention));
            Field(text, string.Join(string.Empty, declaration.Cookies.Select(Of).Order(StringComparer.Ordinal)));
            Field(text, string.Join(string.Empty, declaration.BrowserStorageKeys.Select(Length).Order(StringComparer.Ordinal)));
            Field(text, string.Join(string.Empty, declaration.DataCategories.Select(Length).Order(StringComparer.Ordinal)));
            Field(text, declaration.Processor is { } processor ? Of(processor) : string.Empty);
            return text.ToString();
        }

        private static string Of(CookieDeclaration cookie)
        {
            var text = new StringBuilder();
            Field(text, cookie.Name);
            Field(text, cookie.IsPrefix ? "prefix" : "name");
            Field(text, cookie.Purpose);
            Field(text, cookie.Category.ToString());
            Field(text, Span(cookie.Lifetime));
            Field(text, cookie.FirstParty ? "first-party" : "third-party");
            return Length(text.ToString());
        }

        private static string Of(ProcessorDeclaration processor)
        {
            var text = new StringBuilder();
            Field(text, processor.Name);
            Field(text, processor.Region);
            Field(text, processor.SelfHosted ? "self-hosted" : "third-party");
            Field(text, processor.NoticeLink?.AbsoluteUri ?? string.Empty);
            return text.ToString();
        }

        private static string Span(TimeSpan? span) => span?.Ticks.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        private static string Period(RetentionPeriod? period) => period is { Months: > 0 } months ? months.ToString() : Span(period?.Duration);

        private static void Field(StringBuilder text, string value) => text.Append(Length(value));

        private static string Length(string value) => string.Create(CultureInfo.InvariantCulture, $"{value.Length}:{value};");
    }
}
