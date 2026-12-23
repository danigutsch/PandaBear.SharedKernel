using System.Globalization;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Takes the Measurement Protocol <c>client_id</c> out of the value of the <c>_ga</c> cookie.</summary>
internal static class Ga4ClientId
{
    /// <summary>Takes the client id out of a <c>_ga</c> cookie value <c>GA1.&lt;n&gt;.&lt;random&gt;.&lt;first visit&gt;</c>: its last two numbers.</summary>
    /// <param name="cookie">The cookie value, or <see langword="null"/>.</param>
    /// <returns>The client id, such as <c>1234567890.1700000000</c>, or <see langword="null"/> when the value is not of that form.</returns>
    public static string? Of(string? cookie)
    {
        var parts = cookie?.Split('.');
        return parts is { Length: 4 } && parts[0].StartsWith("GA", StringComparison.Ordinal) && IsNumber(parts[2]) && IsNumber(parts[3])
            ? string.Create(CultureInfo.InvariantCulture, $"{parts[2]}.{parts[3]}")
            : null;
    }

    private static bool IsNumber(string text) => text.Length is > 0 and <= 20 && text.All(char.IsAsciiDigit);
}
