using System.Text;

namespace SharedKernel.Workstation;

/// <summary>The text of an installed PowerShell profile with its encoding and line ends, which every change keeps.</summary>
internal sealed class ProfileText
{
    private static readonly Encoding[] Marked =
    [
        // WHY: The mark of UTF-32 starts with the one of UTF-16, so it comes first.
        new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true),
        new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true),
        new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true),
        new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true),
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
    ];

    private readonly Encoding _encoding;

    private ProfileText(Encoding encoding, string text)
    {
        _encoding = encoding;
        Text = text;
        NewLine = text.Length == 0 ? Environment.NewLine : text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    }

    /// <summary>Gets the text without a byte order mark.</summary>
    public string Text { get; }

    /// <summary>Gets the line end of a new line, which is the one of the system for an empty profile.</summary>
    public string NewLine { get; }

    /// <summary>Reads a profile.</summary>
    /// <exception cref="InvalidOperationException">The bytes are neither UTF-8 nor another Unicode text with a byte order mark.</exception>
    public static ProfileText Parse(ReadOnlySpan<byte> content)
    {
        foreach (var candidate in Marked)
        {
            if (content.StartsWith(candidate.Preamble))
            {
                return new ProfileText(candidate, Decode(candidate, content[candidate.Preamble.Length..]));
            }
        }

        return new ProfileText(TemplateText.Utf8, Decode(TemplateText.Utf8, content));
    }

    /// <summary>Returns another text in the encoding of this one.</summary>
    public byte[] Encode(string text) => [.. _encoding.Preamble, .. _encoding.GetBytes(text)];

    /// <summary>
    /// Returns the text with a line added before the statement that ends the script, or at the end. A text whose last line has no line end
    /// still has none afterwards.
    /// </summary>
    /// <param name="line">The line without a line end.</param>
    /// <param name="stop">The start of the statement, or <see langword="null"/>.</param>
    public string Insert(string line, int? stop)
    {
        var before = Text[..(stop ?? Text.Length)];
        var startsLine = before.Length == 0 || before[^1] == '\n';
        return $"{before}{(startsLine ? string.Empty : NewLine)}{line}{(startsLine || stop is not null ? NewLine : string.Empty)}{Text[before.Length..]}";
    }

    private static string Decode(Encoding encoding, ReadOnlySpan<byte> content)
    {
        try
        {
            return encoding.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            // WHY: The message of the decoder quotes bytes of the file.
            throw new InvalidOperationException("The profile must be UTF-8, or another Unicode text with a byte order mark.");
        }
    }
}
