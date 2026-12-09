namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the lines of an iCalendar or vCard text.</summary>
internal static class RadicaleIcal
{
    /// <summary>Returns the content lines, unfolded as RFC 5545 section 3.1 says: a line over 75 octets is broken and the continuation indented with one space or tab. Reading a line at a time would truncate any long UID and report the canary missing on a perfectly restored tree.</summary>
    /// <param name="text">The text.</param>
    internal static List<string> Unfold(string text)
    {
        List<string> lines = [];
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && raw[0] is ' ' or '\t' && lines.Count > 0)
            {
                lines[^1] += raw[1..];
            }
            else
            {
                lines.Add(raw);
            }
        }

        return lines;
    }

    /// <summary>Returns the value of the first line that starts with <c>UID:</c>.</summary>
    /// <param name="lines">The unfolded lines.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when there is none.</returns>
    internal static string? Uid(IEnumerable<string> lines)
        => lines.FirstOrDefault(static line => line.StartsWith("UID:", StringComparison.Ordinal))?["UID:".Length..].Trim();
}
