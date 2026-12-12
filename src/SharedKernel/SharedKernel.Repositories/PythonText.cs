using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>
/// Whitespace, word boundaries, and token splitting as Python's <c>str</c> and <c>re</c> define them, shared by the
/// link and reference rules so that their results match the Python link linter that <c>verify-links</c> replaces.
/// </summary>
internal static class PythonText
{
    /// <summary>
    /// Python's whitespace (<c>str.isspace</c> and <c>re</c>'s <c>\s</c>) as a regular expression character class body:
    /// .NET's whitespace and the information separators U+001C to U+001F.
    /// </summary>
    public const string Space = @"\s\x1C-\x1F";

    /// <summary>
    /// Python's <c>\w</c> as a character class body: letters, numbers, and the underscore, but not the combining marks
    /// and connectors of .NET's <c>\w</c>.
    /// </summary>
    public const string Word = @"\p{L}\p{N}_";

    /// <summary>Python's <c>\b</c>, built on <see cref="Word"/>.</summary>
    public const string Boundary = "(?:(?<=[" + Word + "])(?![" + Word + "])|(?<![" + Word + "])(?=[" + Word + "]))";

    /// <summary>Reports whether <paramref name="character"/> is whitespace as <c>str.isspace</c> sees it.</summary>
    public static bool IsSpace(char character) => char.IsWhiteSpace(character) || character is >= '\x1C' and <= '\x1F';

    /// <summary>Removes the leading characters that <paramref name="trimmed"/> selects.</summary>
    public static string TrimLeading(string value, Func<char, bool> trimmed)
    {
        var start = 0;
        while (start < value.Length && trimmed(value[start]))
        {
            start++;
        }

        return value[start..];
    }

    /// <summary>Removes the trailing characters that <paramref name="trimmed"/> selects.</summary>
    public static string TrimTrailing(string value, Func<char, bool> trimmed)
    {
        var end = value.Length;
        while (end > 0 && trimmed(value[end - 1]))
        {
            end--;
        }

        return value[..end];
    }

    /// <summary>Splits <paramref name="value"/> at whitespace as <c>str.split()</c> does.</summary>
    public static IEnumerable<string> SplitSpace(string value)
    {
        var start = -1;
        for (var index = 0; index <= value.Length; index++)
        {
            var space = index == value.Length || IsSpace(value[index]);
            if (space && start >= 0)
            {
                yield return value[start..index];
                start = -1;
            }
            else if (!space && start < 0)
            {
                start = index;
            }
        }
    }

    /// <summary>Reports whether <paramref name="value"/> is nonempty and every character is a decimal digit of any script, as <c>str.isdigit</c> sees it.</summary>
    public static bool IsDigits(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        for (var index = 0; index < value.Length; index += char.IsSurrogatePair(value, index) ? 2 : 1)
        {
            if (CharUnicodeInfo.GetDigitValue(value, index) < 0)
            {
                return false;
            }
        }

        return true;
    }
}
