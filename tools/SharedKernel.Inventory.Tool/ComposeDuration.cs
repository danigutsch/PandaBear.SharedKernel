using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a Compose duration, <c>90s</c>, <c>2m</c> or <c>1m30s</c>, or a bare number of seconds, strictly: text that is only partly a duration is not one.</summary>
internal static partial class ComposeDuration
{
    /// <summary>Returns the whole seconds, or <see langword="null"/> when the text is not a duration that Compose reads or is shorter than a second. An unreadable grace period is one nobody can rely on.</summary>
    internal static int? Seconds(string text)
    {
        var trimmed = text.Trim();
        if (WholeNumber().IsMatch(trimmed))
        {
            return int.Parse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture) is var bare and > 0 ? bare : null;
        }

        if (!Whole().IsMatch(trimmed))
        {
            return null;
        }

        var total = 0d;
        foreach (Match part in Part().Matches(trimmed))
        {
            var amount = double.Parse(part.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            total += amount * part.Groups[2].Value switch { "h" => 3600d, "m" => 60d, "s" => 1d, "ms" => 1e-3, "us" or "µs" => 1e-6, _ => 1e-9 };
        }

        return total is >= 1 and < int.MaxValue ? (int)total : null;
    }

    [GeneratedRegex(@"^\d{1,9}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"^(?:\d{1,12}(?:\.\d{1,9})?(?:ns|us|µs|ms|s|m|h))+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Whole();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)(ns|us|µs|ms|s|m|h)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Part();
}
