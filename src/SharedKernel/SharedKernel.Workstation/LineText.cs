namespace SharedKernel.Workstation;

/// <summary>Makes a text file have one line and keeps every other line.</summary>
internal static class LineText
{
    /// <summary>Returns the text with the line at its end, or the text itself when a line already equals it.</summary>
    /// <param name="installed">The text, or <see langword="null"/> when the file does not exist.</param>
    /// <param name="source">The line, with or without a line ending.</param>
    /// <exception cref="InvalidOperationException">A text is not UTF-8, or the source is not one line.</exception>
    public static ReadOnlyMemory<byte> Ensure(ReadOnlyMemory<byte>? installed, ReadOnlyMemory<byte> source)
    {
        var line = TemplateText.Decode(source.Span);
        line = line.EndsWith("\r\n", StringComparison.Ordinal) ? line[..^2] : line.EndsWith('\n', StringComparison.Ordinal) ? line[..^1] : line;
        if (string.IsNullOrWhiteSpace(line) || line.Any(static character => char.IsControl(character) && character != '\t'))
        {
            throw new InvalidOperationException("The source of a line must hold exactly one line of text.");
        }

        if (installed is not { } current)
        {
            return TemplateText.Utf8.GetBytes(line + "\n");
        }

        var text = TemplateText.Decode(current.Span);
        var lines = text.Split('\n');
        if (lines.Any(existing => existing.TrimEnd('\r') == line))
        {
            return current;
        }

        var ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var separator = text.Length == 0 || text.EndsWith('\n', StringComparison.Ordinal) ? string.Empty : ending;
        return TemplateText.Utf8.GetBytes(text + separator + line + ending);
    }
}
