using System.Globalization;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>Writes what a run signs, so that text from commits cannot pass for the output of the command.</summary>
internal static class SigningPreview
{
    /// <summary>What every line starts with that the command did not write itself.</summary>
    public const string QuoteMarker = "  | ";

    private const int MaxDetailLength = 200;

    private const string FreeTextLabel = "author";

    /// <summary>Writes that a commit needs no signature, and which one it is, because it can be another one than the reviewed one.</summary>
    public static async Task WriteSigned(TextWriter output, string branch, string commit, CancellationToken cancellationToken) =>
        await output.WriteLineAsync($"Nothing to sign: {Render(branch)} is at {commit}, which has your signature.".AsMemory(), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Returns the line of a detail. Blank characters that could push the rest of the value to the start of another line are
    /// escaped, and so is one at its end. An author of more than 200 characters is cut with a marker that no value can contain, because a
    /// backslash of a value is doubled. Every other value says what is signed or where it goes, and is never cut.
    /// </summary>
    public static string Describe(string label, string value) =>
        $"{label}: {Render(value, label == FreeTextLabel ? MaxDetailLength : int.MaxValue)}";

    /// <summary>Returns a complete text in one line, with everything escaped that could hide or move a part of it.</summary>
    public static string Render(string text) => Render(text, int.MaxValue);

    /// <summary>Refuses a value that is never cut and whose line would be so long that its end could be missed.</summary>
    /// <param name="name">What the value is.</param>
    /// <param name="value">The value, which has at most 200 characters after unusual ones are escaped.</param>
    /// <exception cref="InvalidOperationException">The value is longer.</exception>
    public static void RequireReviewable(string name, string value)
    {
        var length = Render(value).Length;
        if (length > MaxDetailLength)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"The {name} is too long to review: it has {length} characters, and at most {MaxDetailLength} are accepted."));
        }
    }

    /// <summary>Writes the summary, one line for each detail, the quoted message and the summary again.</summary>
    /// <param name="output">Receives the lines, with backslashes, control characters and unusual blanks escaped.</param>
    /// <param name="summary">What the run does, in one line.</param>
    /// <param name="details">The labels and values that the signature or the push covers.</param>
    /// <param name="message">The message of the commit.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static async Task Write(
        TextWriter output, string summary, (string Label, string Value)[] details, string message, CancellationToken cancellationToken)
    {
        var escaped = Render(summary);
        string[] lines =
        [
            escaped,
            .. details.Select(static detail => Describe(detail.Label, detail.Value)),
            .. SigningRefusal.EscapeLines(message).Select(static line => QuoteMarker + line),
            escaped,
        ];
        foreach (var line in lines)
        {
            await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Render(string text, int limit)
    {
        StringBuilder rendered = new();
        var followsBlank = true;
        var read = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var isBlank = IsBlank(rune);
            read += rune.Utf16SequenceLength;
            var shown = isBlank && (followsBlank || rune.Value != ' ' || read == text.Length)
                ? "\\u" + rune.Value.ToString("X4", CultureInfo.InvariantCulture)
                : SigningRefusal.Escape(rune.ToString());
            if (rendered.Length + shown.Length > limit)
            {
                return rendered.Append(CultureInfo.InvariantCulture, $"\\... (cut, {text.Length} characters)").ToString();
            }

            rendered.Append(shown);
            followsBlank = isBlank;
        }

        return rendered.ToString();
    }

    /// <summary>Returns whether a character looks like a space: any Unicode space, the empty Braille pattern or a Hangul filler.</summary>
    private static bool IsBlank(Rune rune) =>
        Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator || rune.Value is 0x2800 or 0x115F or 0x1160 or 0x3164 or 0xFFA0;
}
