using System.Globalization;
using Microsoft.AspNetCore.Http;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Reads and writes the consent cookie. The value is <c>{catalog version}.{category mask}.{decided at, Unix seconds}</c>; the mask has
/// bit <c>n</c> set when the category with value <c>n</c> is granted. A value that does not parse, or names another catalog version, is
/// no decision.
/// </summary>
internal static class ConsentCookie
{
    private const int MaximumMask = 0b1111;
    private const long MaximumUnixSeconds = 253_402_300_799;

    /// <summary>Parses a cookie value.</summary>
    /// <param name="value">The raw value, or <see langword="null"/>.</param>
    /// <param name="currentVersion">The version of the current catalog.</param>
    /// <param name="granted">The categories the value grants.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    /// <returns><see langword="true"/> for a well-formed value of the current catalog version.</returns>
    public static bool TryRead(string? value, string currentVersion, out ConsentCategory[] granted, out DateTimeOffset decidedAt)
    {
        granted = [];
        decidedAt = default;
        if (string.IsNullOrEmpty(value) || value.Length > 64)
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length != 3
            || !string.Equals(parts[0], currentVersion, StringComparison.Ordinal)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var mask)
            || mask is < 0 or > MaximumMask
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0 or > MaximumUnixSeconds)
        {
            return false;
        }

        granted = Enum.GetValues<ConsentCategory>().Where(category => (mask & (1 << (int)category)) != 0).ToArray();
        decidedAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return true;
    }

    /// <summary>Writes the decision as a cookie.</summary>
    /// <param name="response">The response.</param>
    /// <param name="options">The consent settings.</param>
    /// <param name="catalogVersion">The version of the current catalog.</param>
    /// <param name="granted">The categories the visitor consented to.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    public static void Write(HttpResponse response, ConsentOptions options, string catalogVersion, IEnumerable<ConsentCategory> granted, DateTimeOffset decidedAt)
    {
        var mask = granted.Where(static category => category != ConsentCategory.StrictlyNecessary).Aggregate(0, static (current, category) => current | (1 << (int)category));
        var value = string.Create(CultureInfo.InvariantCulture, $"{catalogVersion}.{mask}.{decidedAt.ToUnixTimeSeconds()}");
        var pathBase = response.HttpContext.Request.PathBase;
        response.Cookies.Append(
            options.CookieName,
            value,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                MaxAge = options.Lifetime,
                Path = pathBase.HasValue ? pathBase.ToUriComponent() : "/",
                IsEssential = true,
            });
    }
}
