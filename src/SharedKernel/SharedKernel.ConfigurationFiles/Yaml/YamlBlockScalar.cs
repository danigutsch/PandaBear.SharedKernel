using System.Text;

namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Decodes literal and folded block scalars without normalizing the source offsets.</summary>
internal static class YamlBlockScalar
{
    /// <summary>Reads a block scalar, leaving the cursor at the next content line.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal static YamlValue Read(string source, YamlLines lines, ref int next, int parentIndent)
    {
        var start = next;
        var folded = source[next++] == '>';
        var (indicator, chomp) = Header(source, lines, ref next);
        var body = lines.Next(lines.End(next));
        var indent = indicator == 0 ? Indentation(source, lines, body, Math.Max(0, parentIndent)) : Math.Max(0, parentIndent) + indicator;
        var result = new StringBuilder();
        var breaks = 0;
        var previousIndented = false;
        while (body < source.Length)
        {
            var end = lines.End(body);
            var first = lines.Spaces(body);
            if (first < end && first - body < indent)
            {
                break;
            }

            var text = source.AsSpan(Math.Min(body + indent, end), Math.Max(0, end - body - indent));
            if (!text.IsEmpty)
            {
                var moreIndented = text[0] is ' ' or '\t';
                AppendBreaks(result, breaks, folded && !moreIndented && !previousIndented);
                result.Append(text);
                previousIndented = moreIndented;
                breaks = 0;
            }

            if (end < source.Length)
            {
                breaks++;
            }

            body = lines.Next(end);
        }

        result.Append('\n', chomp == '+' ? breaks : chomp == '-' || result.Length == 0 ? 0 : Math.Min(1, breaks));
        next = lines.Content(body);
        return new(YamlValueKind.Scalar, start, body, result.ToString());
    }

    private static void AppendBreaks(StringBuilder result, int breaks, bool fold)
    {
        if (!fold || result.Length == 0 || breaks == 0)
        {
            result.Append('\n', breaks);
        }
        else if (breaks == 1)
        {
            result.Append(' ');
        }
        else
        {
            result.Append('\n', breaks - 1);
        }
    }

    private static (int Indent, char Chomp) Header(string source, YamlLines lines, ref int offset)
    {
        var indent = 0;
        var chomp = '\0';
        while (offset < source.Length && source[offset] is not (' ' or '\t' or '\n' or '\r'))
        {
            var value = source[offset++];
            if (value is '+' or '-' && chomp == '\0')
            {
                chomp = value;
            }
            else if (value is >= '1' and <= '9' && indent == 0)
            {
                indent = value - '0';
            }
            else
            {
                throw new FormatException("Invalid YAML block scalar header.");
            }
        }

        while (offset < source.Length && source[offset] is ' ' or '\t')
        {
            offset++;
        }

        return lines.IsEnd(offset) ? (indent, chomp) : throw new FormatException("Unexpected YAML block scalar header text.");
    }

    private static int Indentation(string source, YamlLines lines, int offset, int parentIndent)
    {
        var blankIndent = 0;
        while (offset < source.Length)
        {
            var end = lines.End(offset);
            var first = lines.Spaces(offset);
            if (first != end)
            {
                var indent = first - offset;
                if (indent > parentIndent && blankIndent > indent)
                {
                    throw new FormatException("Ambiguous indentation in YAML block scalar.");
                }

                if (indent > parentIndent)
                {
                    return indent;
                }

                break;
            }

            blankIndent = Math.Max(blankIndent, end - offset);
            offset = lines.Next(end);
        }

        return Math.Max(1, Math.Max(parentIndent + 1, blankIndent));
    }
}
