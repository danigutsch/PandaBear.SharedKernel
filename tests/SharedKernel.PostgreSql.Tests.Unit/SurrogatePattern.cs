namespace SharedKernel.PostgreSql.Tests.Unit;

/// <summary>
/// Spells text with broken characters in letters, because an attribute argument cannot carry a lone surrogate:
/// <c>H</c> and <c>L</c> are the two halves of a pair, <c>0</c> is NUL and <c>R</c> is U+FFFD.
/// </summary>
internal static class SurrogatePattern
{
    /// <summary>A high surrogate, the first half of a pair.</summary>
    public const string High = "\uD83D";
    /// <summary>A low surrogate, the second half of a pair.</summary>
    public const string Low = "\uDE00";
    /// <summary>The replacement character, U+FFFD.</summary>
    public const string Replacement = "\uFFFD";

    /// <summary>Builds the text that <paramref name="pattern"/> spells.</summary>
    /// <param name="pattern">Letters, with <c>H</c>, <c>L</c>, <c>0</c> and <c>R</c> standing for the special characters.</param>
    /// <returns>The text.</returns>
    public static string Text(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return pattern
            .Replace("H", High, StringComparison.Ordinal)
            .Replace("L", Low, StringComparison.Ordinal)
            .Replace("0", "\0", StringComparison.Ordinal)
            .Replace("R", Replacement, StringComparison.Ordinal);
    }
}
