using System.Text;

namespace SharedKernel.Secrets;

/// <summary>
/// Finds the one <c>sops:</c> block of a SOPS-written YAML file and has <see cref="SopsYamlBlock"/> convert it into JSON with the shared YAML
/// reader. Anything outside the subset that SOPS writes, a tab indent, a repeated key, or a second <c>sops:</c> block yields
/// <see langword="null"/>. The lines outside the block are left as text for <see cref="PlainValueScanner"/>.
/// </summary>
internal static class SopsYamlSubset
{
    /// <summary>
    /// Returns the JSON object <c>{"sops": ...}</c> and the lines outside the <c>sops</c> block, or <see langword="null"/> when the text is outside
    /// the subset. It is deliberately strict about the top level: a byte order mark, a document marker or directive, a tab indent, a top-level
    /// anchor, alias, tag, flow collection, or sequence, and any top-level key that reads as <c>sops</c> without being spelled <c>sops:</c> exactly
    /// all fail, so a fake block cannot hide the real one.
    /// </summary>
    public static (string Json, List<string> DataLines)? Read(string yaml)
    {
        if (yaml.Contains('\uFEFF', StringComparison.Ordinal))
        {
            return null;
        }

        var lines = yaml.ReplaceLineEndings("\n").Split('\n');
        var start = -1;
        for (var index = 0; index < lines.Length; index++)
        {
            var kind = ClassifyTopLevel(lines[index]);
            if (kind == TopLevel.Invalid)
            {
                return null;
            }

            if (kind != TopLevel.Sops)
            {
                continue;
            }

            if (start >= 0)
            {
                return null;
            }

            start = index;
        }

        if (start < 0)
        {
            return null;
        }

        StringBuilder block = new();
        var blockEnd = start + 1;
        for (; blockEnd < lines.Length; blockEnd++)
        {
            var line = lines[blockEnd];
            var trimmed = line.TrimStart(' ');
            if (trimmed.Length == 0 || (trimmed[0] == '#' && trimmed[1..].Trim().Length == 0))
            {
                continue;
            }

            // WHY: A comment inside the metadata is refused, so nothing in the block is left unexamined.
            if (trimmed[0] == '#' && line[0] == ' ')
            {
                return null;
            }

            if (line[0] != ' ')
            {
                break;
            }

            block.Append(line).Append('\n');
        }

        var json = SopsYamlBlock.ToJson(block.ToString());
        return json is null ? null : (json, [.. lines.Take(start), .. lines.Skip(blockEnd)]);
    }

    /// <summary>
    /// Returns whether the text has a YAML tag or a <c>%</c> directive anywhere: a <c>!</c> that starts a line or follows a space, tab, <c>[</c>, <c>{</c>, or
    /// <c>,</c>, or a line that starts with <c>%</c>. go-yaml decodes tagged scalars (<c>!!binary c29wcw==</c> is the key <c>sops</c>), so no tag is
    /// accepted: a fully encrypted file has none, and refusing them is cheaper than reading each one. An exclamation mark inside a word is not a tag.
    /// </summary>
    public static bool HasTag(string yaml)
    {
        foreach (var line in yaml.ReplaceLineEndings("\n").Split('\n'))
        {
            var trimmed = line.TrimStart(' ', '\t');
            if (trimmed.StartsWith('%', StringComparison.Ordinal) || trimmed.StartsWith('!', StringComparison.Ordinal))
            {
                return true;
            }

            for (var index = line.IndexOf('!', StringComparison.Ordinal); index > 0; index = line.IndexOf('!', index + 1, StringComparison.Ordinal))
            {
                if (line[index - 1] is ' ' or '\t' or '[' or '{' or ',')
                {
                    return true;
                }
            }
        }

        return false;
    }

    private enum TopLevel
    {
        Other,
        Sops,
        Invalid,
    }

    /// <summary>Classifies one line at column zero, and refuses a tab indent anywhere.</summary>
    private static TopLevel ClassifyTopLevel(string line)
    {
        if (line.Length == 0)
        {
            return TopLevel.Other;
        }

        if (line[0] == '\t' || line.TrimStart(' ').StartsWith('\t', StringComparison.Ordinal))
        {
            return TopLevel.Invalid;
        }

        if (line[0] is ' ' or '#')
        {
            return TopLevel.Other;
        }

        if (IsMarker(line, "---") || IsMarker(line, "...") || line[0] is '%' or '-' or '?' or '&' or '*' or '!' or '{' or '[' or '|' or '>' or '@' or '`')
        {
            return TopLevel.Invalid;
        }

        var colon = FindMappingColon(line);
        if (colon < 1)
        {
            return TopLevel.Invalid;
        }

        var key = line[..colon].Trim(' ', '\t', '"', '\'');
        var value = line[(colon + 1)..].Trim(' ');
        if (key == "<<" || (value.Length > 0 && value[0] is '&' or '*' or '!' or '{' or '[' && value is not ("[]" or "{}")))
        {
            return TopLevel.Invalid;
        }

        if (!string.Equals(key, "sops", StringComparison.OrdinalIgnoreCase))
        {
            return TopLevel.Other;
        }

        // WHY: Anything that reads as the metadata key must be spelled exactly 'sops:' with nothing after it.
        return line.StartsWith("sops:", StringComparison.Ordinal) && value.Length == 0 ? TopLevel.Sops : TopLevel.Invalid;
    }

    private static bool IsMarker(string line, string marker) =>
        line.StartsWith(marker, StringComparison.Ordinal) && (line.Length == 3 || line[3] is ' ' or '\t');

    /// <summary>Finds the colon that ends a mapping key: outside quotes, followed by a space or the end of the line.</summary>
    public static int FindMappingColon(string text)
    {
        if (text[0] is '"' or '\'')
        {
            var close = text.IndexOf(text[0], 1, StringComparison.Ordinal);
            if (close < 0)
            {
                return -1;
            }

            var after = close + 1;
            while (after < text.Length && text[after] == ' ')
            {
                after++;
            }

            return after < text.Length && text[after] == ':' && (after + 1 == text.Length || text[after + 1] == ' ') ? after : -1;
        }

        if (text[0] is '[' or '{')
        {
            return -1;
        }

        for (var index = 1; index < text.Length; index++)
        {
            if (text[index] == ':' && (index + 1 == text.Length || text[index + 1] == ' '))
            {
                return index;
            }
        }

        return -1;
    }
}
