using System.Text;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks that this process can compare names that are not ASCII.</summary>
internal static class UnicodeData
{
    /// <summary>
    /// Gets whether the process has the data of Unicode 14 for the case, and of Unicode 13 for the composed and decomposed forms. In the invariant
    /// globalization mode .NET returns a text unchanged instead of composing it, and does not say so.
    /// </summary>
    public static bool IsAvailable { get; } =
        "e\u0301".Normalize(NormalizationForm.FormC) == "\u00e9"
        && "\u00e9".Normalize(NormalizationForm.FormD) == "e\u0301"
        && "\U00011935\U00011930".Normalize(NormalizationForm.FormC) == "\U00011938"
        && Rune.ToLowerInvariant(new Rune(0x10570)).Value == 0x10597;

    /// <summary>Refuses a text that is not ASCII, because its comparison could be wrong without the data.</summary>
    /// <param name="texts">The paths and patterns.</param>
    /// <exception cref="InvalidOperationException">A text is not ASCII.</exception>
    public static void RequireAscii(IEnumerable<string> texts)
    {
        if (texts.FirstOrDefault(static text => !Ascii.IsValid(text)) is { } text)
        {
            RequireAscii(text, text);
        }
    }

    /// <summary>Refuses a text that is not ASCII, without its content in the message.</summary>
    /// <param name="text">The path.</param>
    /// <param name="name">What the message calls it.</param>
    /// <exception cref="InvalidOperationException">The text is not ASCII.</exception>
    public static void RequireAscii(string text, string name)
    {
        if (!Ascii.IsValid(text))
        {
            throw new InvalidOperationException(
                $"{name} has characters that are not ASCII, and this process has no Unicode data to compare them. Install a current ICU library, and do not set DOTNET_SYSTEM_GLOBALIZATION_INVARIANT.");
        }
    }
}
