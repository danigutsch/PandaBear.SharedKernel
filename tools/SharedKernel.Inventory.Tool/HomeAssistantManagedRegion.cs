using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>The part of <c>configuration.yaml</c> that a delivery owns: the declared files, verbatim, between two marker lines.</summary>
/// <param name="Begin">The line that opens the region.</param>
/// <param name="End">The line that closes the region.</param>
internal sealed record HomeAssistantManagedRegion(string Begin, string End)
{
    /// <summary>Renders the files in name order, each with its own heading and exactly as written, between the markers.</summary>
    public string Render(IReadOnlyDictionary<string, string> files)
    {
        var parts = new List<string>
        {
            Begin,
            "#",
            "# The files named below, from the declared source directory, verbatim.",
            "# Edit them there and deliver again; an edit here is",
            "# overwritten without being read."
        };
        foreach (var (name, text) in files.OrderBy(static file => file.Key, StringComparer.Ordinal))
        {
            parts.AddRange(["", $"# --- {name} ---", text.Trim('\n')]);
        }

        parts.AddRange([End, ""]);
        return string.Join('\n', parts);
    }

    /// <summary>Returns the text without the region, so the rest is exactly what the appliance owns.</summary>
    /// <exception cref="InvalidDataException">The markers are repeated or the region is not closed, so its end is unknown and nothing would be preserved.</exception>
    public string Strip(string text)
    {
        var start = text.IndexOf(Begin, StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }

        var close = text.IndexOf(End, start + Begin.Length, StringComparison.Ordinal);
        if (close < 0 || text.IndexOf(Begin, start + Begin.Length, StringComparison.Ordinal) >= 0 || text.IndexOf(End, close + End.Length, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidDataException("The managed region of configuration.yaml is not closed exactly once; remove it by hand and deliver again.");
        }

        var tail = text[(close + End.Length)..];
        return text[..start].TrimEnd('\n') + (tail.Trim().Length > 0 ? "\n" + tail.TrimStart('\n') : "\n");
    }

    /// <summary>Returns the file with the region rewritten, or null when it is already in step.</summary>
    /// <exception cref="InvalidDataException">The file declares a key outside the region that a declared file also declares, or the rewrite would not keep what is already in it.</exception>
    public string? Update(string text, IReadOnlyDictionary<string, string> files)
    {
        var rest = Strip(text);
        var clashing = files.Keys.Order(StringComparer.Ordinal).Select(static name => name.EndsWith(".yaml", StringComparison.Ordinal) ? name[..^5] : name)
            .Where(key => Regex.IsMatch(rest, "^" + Regex.Escape(key) + ":", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2))).ToArray();
        if (clashing.Length > 0)
        {
            // WHY: Two top-level keys of one name are a file the appliance refuses to load, and nothing is taken over silently.
            throw new InvalidDataException("configuration.yaml already declares " + string.Join(", ", clashing.Select(static key => $"`{key}:`"))
                + " outside the managed region; remove it by hand and deliver again.");
        }

        var updated = new StringBuilder(rest.TrimEnd('\n')).Append("\n\n").Append(Render(files)).ToString();
        // WHY: The file is rewritten whole, so what is outside the region has to survive the round trip. Checked rather than assumed.
        if (Strip(updated).Trim() != rest.Trim())
        {
            throw new InvalidDataException("Refusing a configuration.yaml that does not keep what is already in it; the region is the only part the delivery owns.");
        }

        return updated == text ? null : updated;
    }
}
