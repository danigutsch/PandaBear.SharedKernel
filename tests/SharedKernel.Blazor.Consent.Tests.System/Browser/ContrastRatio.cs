using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Blazor.Consent.Tests.System.Browser;

/// <summary>The WCAG contrast ratio of two opaque computed CSS colours such as <c>rgb(31, 41, 55)</c>.</summary>
internal static partial class ContrastRatio
{
    /// <summary>Computes the ratio.</summary>
    /// <param name="first">The first computed colour.</param>
    /// <param name="second">The second computed colour.</param>
    /// <returns>The ratio, from 1 to 21.</returns>
    public static double Between(string first, string second)
    {
        var one = Luminance(first);
        var two = Luminance(second);
        return (Math.Max(one, two) + 0.05) / (Math.Min(one, two) + 0.05);
    }

    /// <summary>Computes the relative luminance of a colour.</summary>
    /// <param name="computed">The computed colour.</param>
    /// <returns>The luminance, from 0 to 1.</returns>
    public static double Luminance(string computed)
    {
        var channels = Number().Matches(computed).Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture) / 255).Take(3).Select(Linear).ToArray();
        return channels.Length == 3 ? (0.2126 * channels[0]) + (0.7152 * channels[1]) + (0.0722 * channels[2]) : throw new FormatException("Not an rgb() colour: " + computed);
    }

    private static double Linear(double value) => value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex Number();
}
