using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Reads the stylesheet of the package and measures its colours.</summary>
internal static partial class ConsentStylesheet
{
    /// <summary>Reads the stylesheet of the package.</summary>
    /// <returns>The text.</returns>
    public static string Text() => File.ReadAllText(Path.Combine(Testing.RepositoryRoot.Locate("SharedKernel.slnx"), "src", "SharedKernel", "SharedKernel.Blazor.Consent", "wwwroot", "consent.css"));

    /// <summary>Reads the colour tokens, each as <c>var(--site-x, light-dark(#light, #dark))</c>.</summary>
    /// <returns>The light and dark value by token name without the <c>--consent-color-</c> prefix.</returns>
    public static Dictionary<string, (string Light, string Dark)> Tokens() => TokenPattern().Matches(Text())
        .DistinctBy(match => match.Groups[1].Value)
        .ToDictionary(match => match.Groups[1].Value, match => (match.Groups[2].Value, match.Groups[3].Value), StringComparer.Ordinal);

    /// <summary>Computes the WCAG contrast ratio of two hex colours.</summary>
    /// <param name="first">A colour such as <c>#1f2937</c>.</param>
    /// <param name="second">Another colour.</param>
    /// <returns>The ratio, at least one.</returns>
    public static double Contrast(string first, string second)
    {
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int start)
        {
            var value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    [GeneratedRegex(@"--consent-color-([a-z-]+):\s*var\(--site-[a-z-]+,\s*light-dark\((#[0-9a-f]{6}),\s*(#[0-9a-f]{6})\)\)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TokenPattern();

    /// <summary>Lists the CSS classes that a markup text writes.</summary>
    /// <param name="markup">The markup.</param>
    /// <returns>The distinct class names.</returns>
    public static string[] ClassNames(string markup) =>
        [.. ClassPattern().Matches(markup).SelectMany(match => match.Groups[1].Value.Split(' ')).Distinct()];

    [GeneratedRegex("class=\"([^\"]+)\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ClassPattern();
}
