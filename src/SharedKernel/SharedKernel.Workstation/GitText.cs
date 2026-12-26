using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Finds places in the text of a Git configuration without changing a byte of the rest.</summary>
internal static class GitText
{
    /// <summary>Returns the length of a byte order mark, which Git accepts only at the start of a file.</summary>
    public static int MarkLength(ReadOnlySpan<byte> content) => content.StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;

    /// <summary>Returns the index after the end of the line that contains <paramref name="start"/>.</summary>
    public static int EndOfLine(string text, int start)
    {
        var newline = text.IndexOf('\n', start, StringComparison.Ordinal);
        return newline >= 0 ? newline + 1 : text.Length;
    }

    /// <summary>Returns the lines that set a key, with every character quoted that Git would read as syntax.</summary>
    /// <param name="key">The key as Git prints it: a section, optionally a subsection, and a name with <c>.</c> between them.</param>
    /// <param name="value">The value.</param>
    public static string Entry(string key, string value)
    {
        var first = key.IndexOf('.', StringComparison.Ordinal);
        var last = key.LastIndexOf('.', StringComparison.Ordinal);
        var section = first == last ? key[..first] : $"{key[..first]} \"{Quoted(key[(first + 1)..last])}\"";
        return $"[{section}]\n\t{key[(last + 1)..]} = \"{Quoted(value).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal)}\"\n";
    }

    /// <summary>Returns whether only comments and blank lines come between a line start and the next section, or the end.</summary>
    public static bool IsEndOfSection(string text, int start)
    {
        var next = SkipRemarks(text, start);
        return next == text.Length || Line(text, next)[0] == '[';
    }

    /// <summary>
    /// Puts an include where the identity that it brings wins over the name, the address, and a declared signing key of a <c>[user]</c> section
    /// that starts the configuration, and loses to everything after that. Without such a section the include comes first.
    /// </summary>
    /// <param name="original">The configuration without a byte order mark.</param>
    /// <param name="directive">The lines of the include.</param>
    /// <param name="signingKeys">The signing keys that a commissioned identity replaces. Any other one stays an override.</param>
    public static byte[] IncludeIdentity(byte[] original, byte[] directive, IReadOnlyList<string> signingKeys)
    {
        var text = Encoding.Latin1.GetString(original);
        var section = SkipRemarks(text, 0);
        if (section == text.Length || !Line(text, section).Equals("[user]", StringComparison.OrdinalIgnoreCase))
        {
            return [.. directive, .. original];
        }

        var start = EndOfLine(text, section);
        StringBuilder kept = new(text[..start]);
        StringBuilder overrides = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        while (start < text.Length && !Line(text, start).StartsWith('[', StringComparison.Ordinal))
        {
            var end = EndOfLine(text, start);
            var line = Line(text, start);
            if (end < text.Length && !IsRemark(line) && line.EndsWith('\\', StringComparison.Ordinal))
            {
                // WHY: A value that goes on in the next line cannot be moved line by line.
                return [.. directive, .. original];
            }

            (IsRemark(line) || IsReplaced(line, seen, signingKeys) ? kept : overrides).Append(text, start, end - start);
            start = end;
        }

        // WHY: The last line can lack its end or finish with a backslash. Two line ends finish it either way.
        kept.Append("\n\n").Append(Encoding.ASCII.GetString(directive));
        if (overrides.Length != 0)
        {
            kept.Append("[user]\n").Append(overrides).Append("\n\n");
        }

        return Encoding.Latin1.GetBytes(kept.Append(text, start, text.Length - start).ToString());
    }

    private static string Quoted(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static int SkipRemarks(string text, int start)
    {
        while (start < text.Length && IsRemark(Line(text, start)))
        {
            start = EndOfLine(text, start);
        }

        return start;
    }

    private static string Line(string text, int start) => text[start..EndOfLine(text, start)].Trim();

    private static bool IsRemark(string line) => line.Length == 0 || line[0] is '#' or ';';

    private static bool IsReplaced(string line, HashSet<string> seen, IReadOnlyList<string> signingKeys)
    {
        var equals = line.IndexOf('=', StringComparison.Ordinal);
        var key = equals < 0 ? string.Empty : line[..equals].Trim();
        var isFirst = seen.Add(key);
        return isFirst && key.ToUpperInvariant() switch
        {
            "NAME" or "EMAIL" => true,
            "SIGNINGKEY" => signingKeys.Contains(line[(equals + 1)..].Trim().Trim('"')),
            _ => false,
        };
    }
}
