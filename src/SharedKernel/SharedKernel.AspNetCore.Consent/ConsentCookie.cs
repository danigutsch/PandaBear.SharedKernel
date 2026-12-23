using System.Globalization;
using Microsoft.AspNetCore.Http;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Reads and writes the consent cookie. The value is <c>{catalog version}.{category mask}.{decided at, Unix seconds}</c>, followed by
/// <c>.{record id}</c> when the decision was written to an <see cref="IConsentRecordStore" />; the mask has bit <c>n</c> set when the
/// category with value <c>n</c> is granted. A value that does not parse, or names another catalog version, is no decision.
/// </summary>
internal static class ConsentCookie
{
    private const int MaximumMask = 0b1111;
    private const long MaximumUnixSeconds = 253_402_300_799;

    /// <summary>
    /// The longest value: a 16-character catalog version, a 2-digit mask, 12 digits of seconds and a 22-character record id with their
    /// three separators are 55 characters, so nothing longer is parsed.
    /// </summary>
    private const int MaximumLength = 64;

    /// <summary>Parses a cookie value.</summary>
    /// <param name="value">The raw value, or <see langword="null"/>.</param>
    /// <param name="currentVersion">The version of the current catalog.</param>
    /// <param name="granted">The categories the value grants.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    /// <param name="recordId">The id of the record of the decision, or <see langword="null"/> when the value has none.</param>
    /// <returns><see langword="true"/> for a well-formed value of the current catalog version.</returns>
    public static bool TryRead(string? value, string currentVersion, out ConsentCategory[] granted, out DateTimeOffset decidedAt, out string? recordId)
    {
        granted = [];
        decidedAt = default;
        recordId = null;
        if (string.IsNullOrEmpty(value) || value.Length > MaximumLength)
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length is not (3 or 4)
            || (parts.Length == 4 && !ConsentRecord.IsId(parts[3]))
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
        recordId = parts.Length == 4 ? parts[3] : null;
        return true;
    }

    /// <summary>Expires the consent cookie when the request sent one, so an earlier decision does not stay in force.</summary>
    /// <param name="context">The request.</param>
    /// <param name="options">The consent settings.</param>
    public static void Expire(HttpContext context, ConsentOptions options)
    {
        if (context.Request.Cookies.ContainsKey(options.CookieName))
        {
            var pathBase = context.Request.PathBase;
            context.Response.Cookies.Delete(
                options.CookieName,
                new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = pathBase.HasValue ? pathBase.ToUriComponent() : "/" });
        }
    }

    /// <summary>Writes the decision as a cookie.</summary>
    /// <param name="response">The response.</param>
    /// <param name="options">The consent settings.</param>
    /// <param name="catalogVersion">The version of the current catalog.</param>
    /// <param name="granted">The categories the visitor consented to.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    /// <param name="recordId">The id of the stored record of the decision, or <see langword="null"/> for none.</param>
    public static void Write(HttpResponse response, ConsentOptions options, string catalogVersion, IEnumerable<ConsentCategory> granted, DateTimeOffset decidedAt, string? recordId)
    {
        var mask = granted.Where(static category => category != ConsentCategory.StrictlyNecessary).Aggregate(0, static (current, category) => current | (1 << (int)category));
        var value = string.Create(CultureInfo.InvariantCulture, $"{catalogVersion}.{mask}.{decidedAt.ToUnixTimeSeconds()}");
        if (recordId is not null)
        {
            value += "." + recordId;
        }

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
