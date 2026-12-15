using System.Globalization;
using System.Text;

namespace SharedKernel.InputNormalization;

/// <summary>
/// Validates a stored identifier or short label, such as an actor, subject or evidence reference, that an application
/// compares and logs but never normalizes.
/// </summary>
/// <remarks>
/// A valid value is not empty, has at most the given number of UTF-16 code units, and does not start or end with white
/// space, so two spellings of the same value cannot be stored. It contains no control character (category Cc), no format
/// character (Cf, such as a bidirectional mark, embedding, override or isolate, a zero-width character or the soft
/// hyphen), no line or paragraph separator (U+2028, U+2029) and no unpaired surrogate. Inner spaces and every other
/// letter, mark, digit, symbol and emoji are allowed, so a display name stays valid. The check does not replace the
/// domain's own format rule, such as an allow-list of characters.
/// </remarks>
public static class BoundedIdentifier
{
    /// <summary>Returns whether the value is a valid bounded identifier.</summary>
    /// <param name="value">The value to check.</param>
    /// <param name="maxLength">The longest accepted value, in UTF-16 code units.</param>
    /// <returns><see langword="true" /> when the value meets every rule of the type.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength" /> is not positive.</exception>
    public static bool IsValid(string? value, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);

        if (string.IsNullOrEmpty(value) || value.Length > maxLength
            || char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]))
        {
            return false;
        }

        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != System.Buffers.OperationStatus.Done
                || IsHidden(rune))
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    /// <summary>Requires a valid bounded identifier.</summary>
    /// <param name="value">The value to check.</param>
    /// <param name="maxLength">The longest accepted value, in UTF-16 code units.</param>
    /// <param name="parameterName">The parameter name that the exception reports.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength" /> is not positive.</exception>
    /// <exception cref="ArgumentException">Thrown when the value is not valid; the message states the rule and never repeats the value.</exception>
    public static void Require(string? value, int maxLength, string parameterName)
    {
        if (!IsValid(value, maxLength))
        {
            throw new ArgumentException(
                $"The value must be 1 to {maxLength.ToString(CultureInfo.InvariantCulture)} characters, without surrounding white space, control, format or separator characters.",
                parameterName);
        }
    }

    private static bool IsHidden(Rune rune) => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
