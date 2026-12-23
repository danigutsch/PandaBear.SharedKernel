using System.Text.RegularExpressions;

namespace SharedKernel.Blazor.Consent;

/// <summary>The patterns that decide whether a configured text may be written into a script or an attribute.</summary>
internal static partial class TagValue
{
    /// <summary>Tells whether a text is a Google tag id.</summary>
    /// <param name="value">The text, or <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the whole text matches the strict pattern.</returns>
    public static bool IsGoogleTagId(string? value) => value is not null && GoogleTagIdPattern().IsMatch(value);

    /// <summary>Tells whether a text is a pixel id.</summary>
    /// <param name="value">The text, or <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the whole text matches the strict pattern.</returns>
    public static bool IsPixelId(string? value) => value is not null && PixelIdPattern().IsMatch(value);

    /// <summary>Tells whether a text is a nonce.</summary>
    /// <param name="value">The text, or <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the whole text matches the strict pattern.</returns>
    public static bool IsNonce(string? value) => value is not null && NoncePattern().IsMatch(value);

    /// <summary>Tells whether a text is an event id.</summary>
    /// <param name="value">The text, or <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the whole text matches the strict pattern.</returns>
    public static bool IsEventId(string? value) => value is not null && EventIdPattern().IsMatch(value);

    /// <summary>Tells whether a text is a region code.</summary>
    /// <param name="value">The text, or <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the whole text matches the strict pattern.</returns>
    public static bool IsRegion(string? value) => value is not null && RegionPattern().IsMatch(value);

    [GeneratedRegex("^(G|GT|AW)-[A-Z0-9]{4,20}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex GoogleTagIdPattern();

    [GeneratedRegex("^[0-9]{5,20}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PixelIdPattern();

    [GeneratedRegex("^[A-Za-z0-9+/_-]{8,128}={0,2}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex NoncePattern();

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,64}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EventIdPattern();

    [GeneratedRegex("^[A-Z]{2}(-[A-Z0-9]{1,3})?\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex RegionPattern();
}
