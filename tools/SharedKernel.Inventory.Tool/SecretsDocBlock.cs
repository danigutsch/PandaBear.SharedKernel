namespace SharedKernel.Inventory.Tool;

/// <summary>Replaces the lines between two marker lines of a document and leaves every other byte alone.</summary>
internal static class SecretsDocBlock
{
    /// <summary>Replaces the block, markers included.</summary>
    /// <param name="document">The document.</param>
    /// <param name="begin">The marker line that opens the block.</param>
    /// <param name="end">The marker line that closes it.</param>
    /// <param name="block">The new lines, which start with <paramref name="begin"/> and end with <paramref name="end"/>.</param>
    /// <exception cref="FormatException">A marker is missing, is on more than one line, or the closing one is not after the opening one.</exception>
    internal static string Replace(string document, string begin, string end, IReadOnlyList<string> block)
    {
        var lines = document.Split('\n');
        var opening = Only(lines, begin);
        var closing = Only(lines, end);
        if (closing < opening)
        {
            throw new FormatException("The closing marker line is before the opening one.");
        }

        var crlf = document.Contains("\r\n", StringComparison.Ordinal);
        var tail = lines[closing].EndsWith('\r', StringComparison.Ordinal) ? "\r" : string.Empty;
        var inserted = block.Select((line, position) => line + (position == block.Count - 1 ? tail : crlf ? "\r" : string.Empty));
        return string.Join('\n', lines.Take(opening).Concat(inserted).Concat(lines.Skip(closing + 1)));
    }

    private static int Only(string[] lines, string marker)
    {
        var found = Enumerable.Range(0, lines.Length).Where(index => lines[index].TrimEnd() == marker).ToArray();
        return found.Length == 1 ? found[0] : throw new FormatException(found.Length == 0 ? "A marker line is missing from the document." : "A marker line appears more than once in the document.");
    }
}
