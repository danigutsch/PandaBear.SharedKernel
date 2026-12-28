using System.Text.RegularExpressions;

namespace SharedKernel.Testing.Web;

/// <summary>
/// Shared assertions for the text of a style sheet.
/// </summary>
public static partial class StyleSheetAssertions
{
    /// <summary>
    /// Verifies that every <c>max-width</c> declaration of a style sheet has one of the named widths as its value, so that a page cannot
    /// introduce a width of its own. A <c>max-width</c> in the condition of a media or container query names a screen or a container, not
    /// a limit of the content, and is not checked; neither are comments and custom properties.
    /// </summary>
    /// <param name="styleSheet">The CSS text.</param>
    /// <param name="namedWidths">
    /// The values a <c>max-width</c> declaration may have, as written in the style sheet, for example <c>var(--page)</c>. A value is
    /// compared after trimming, by ordinal comparison.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="namedWidths"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="styleSheet"/> or <paramref name="namedWidths"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a <c>max-width</c> declaration has another value; the message lists each such value once. Also thrown when the style
    /// sheet has no <c>max-width</c> declaration, because then nothing was checked.
    /// </exception>
    public static void AllWidthLimitsNamed(string styleSheet, IEnumerable<string> namedWidths)
    {
        ArgumentNullException.ThrowIfNull(styleSheet);
        ArgumentNullException.ThrowIfNull(namedWidths);
        var named = namedWidths.Select(static width => width.Trim()).ToHashSet(StringComparer.Ordinal);
        if (named.Count == 0)
        {
            throw new ArgumentException("At least one named width is required.", nameof(namedWidths));
        }

        var limits = WidthLimit().Matches(Comment().Replace(styleSheet, " ")).Select(static limit => limit.Groups["value"].Value.Trim()).ToList();
        if (limits.Count == 0)
        {
            throw new InvalidOperationException("Expected the style sheet to limit a width, but it has no 'max-width' declaration.");
        }

        var others = limits.Where(limit => !named.Contains(limit)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (others.Count != 0)
        {
            throw new InvalidOperationException(
                $"Expected every 'max-width' to be one of {Quote(named.Order(StringComparer.Ordinal))}, but found {Quote(others)}.");
        }
    }

    private static string Quote(IEnumerable<string> values) => string.Join(", ", values.Select(static value => $"'{value}'"));

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    // A declaration follows the start of a block or another declaration; the condition of a query follows a parenthesis.
    [GeneratedRegex(@"(?<=(?:^|[{;])\s*)max-width\s*:(?<value>[^;{}]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WidthLimit();
}
