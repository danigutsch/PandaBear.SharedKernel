namespace SharedKernel.Workstation;

/// <summary>Sets one key of <c>wsl.conf</c> and keeps every other line, comment, and line ending.</summary>
internal static class WslConfText
{
    private static readonly char[] Comment = [';', '#'];

    /// <summary>Returns the text with a key set, or the same text when it already has the value.</summary>
    /// <param name="text">The text of the file.</param>
    /// <param name="section">The section.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">The section or the key is there more than once, so it is not clear which one counts.</exception>
    public static string Set(string text, string section, string key, string value)
    {
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        var (start, index) = Find(lines, section, key);
        if (index >= 0)
        {
            var line = lines[index];
            var first = line.IndexOf('=', StringComparison.Ordinal) + 1;
            var comment = line.IndexOfAny(Comment, first);
            if (AreEqual(line[first..(comment < 0 ? line.Length : comment)].Trim(), value))
            {
                return text;
            }

            lines[index] = line[..first] + value + (comment < 0 ? string.Empty : " " + line[comment..]);
            return string.Join(newline, lines);
        }

        if (start >= 0)
        {
            lines.Insert(start + 1, $"{key}={value}");
            return string.Join(newline, lines);
        }

        var separator = text is "" or [.., '\n'] ? string.Empty : newline;
        return $"{text}{separator}[{section}]{newline}{key}={value}{newline}";
    }

    private static (int Section, int Key) Find(List<string> lines, string section, string key)
    {
        var (start, found) = (-1, -1);
        var isInside = false;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index].Split(Comment)[0].Trim();
            if (line is ['[', .. var title, ']'])
            {
                isInside = title.Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
                start = isInside ? Once(start, index, $"the section [{section}]") : start;
            }
            else if (isInside && line.Split('=', 2) is [var name, _] && name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                found = Once(found, index, $"the key {key} of [{section}]");
            }
        }

        return (start, found);
    }

    private static int Once(int earlier, int index, string name) =>
        earlier < 0 ? index : throw new InvalidOperationException($"/etc/wsl.conf has {name} more than once. Remove one of them first.");

    /// <summary>Compares the values of a truth value without case, as WSL does, and others exactly.</summary>
    private static bool AreEqual(string installed, string declared) =>
        installed.Equals(declared, bool.TryParse(declared, out _) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
