using System.Globalization;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Makes text safe to print that a guest, its provider, or another program that an attacker can influence has written.</summary>
internal static class UntrustedText
{
    private const int MaxLength = 200;

    /// <summary>
    /// Returns the text without surrounding white space, cut to 200 characters. Each control, format, separator, combining, surrogate, private,
    /// and unassigned character, each space other than the plain one, and each backslash becomes <c>\uXXXX</c>. So no escape sequence, line break,
    /// change of the direction, or look-alike of an escaped character reaches a terminal or a log.
    /// </summary>
    /// <param name="text">The text. <see langword="null"/> gives an empty text.</param>
    public static string Shown(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        StringBuilder shown = new();
        foreach (var character in trimmed.AsSpan(0, Math.Min(trimmed.Length, MaxLength)))
        {
            if (IsPlain(character))
            {
                shown.Append(character);
            }
            else
            {
                shown.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
            }
        }

        return trimmed.Length > MaxLength ? shown.Append("...").ToString() : shown.ToString();
    }

    private static bool IsPlain(char character) => character == ' ' || (character != '\\' && char.GetUnicodeCategory(character) is not (
        UnicodeCategory.Control
        or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator
        or UnicodeCategory.SpaceSeparator
        or UnicodeCategory.NonSpacingMark
        or UnicodeCategory.SpacingCombiningMark
        or UnicodeCategory.EnclosingMark
        or UnicodeCategory.Surrogate
        or UnicodeCategory.PrivateUse
        or UnicodeCategory.OtherNotAssigned));
}
