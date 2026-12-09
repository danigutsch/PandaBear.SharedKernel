namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Tracks original offsets across LF, CRLF and CR source lines.</summary>
internal sealed class YamlLines(string source)
{
    /// <summary>Returns the zero-based column of a source offset.</summary>
    internal int Column(int offset)
    {
        var prefix = source.AsSpan(0, offset);
        var start = prefix.LastIndexOfAny('\n', '\r') + 1;
        return offset - (start == 0 && (source.Length > 0 && source[0] == '\uFEFF') ? 1 : start);
    }

    /// <summary>Skips leading space characters.</summary>
    internal int Spaces(int start)
    {
        var end = start;
        while (end < source.Length && source[end] == ' ')
        {
            end++;
        }

        return end;
    }

    /// <summary>Finds the end of the current physical line.</summary>
    internal int End(int offset)
    {
        var end = source.AsSpan(offset).IndexOfAny('\n', '\r');
        return end < 0 ? source.Length : offset + end;
    }

    /// <summary>Advances past a physical line ending.</summary>
    internal int Next(int end)
    {
        if (end == source.Length)
        {
            return end;
        }

        return end + (source[end] == '\r' && end + 1 < source.Length && source[end + 1] == '\n' ? 2 : 1);
    }

    /// <summary>Finds the next content line after blank lines and comments.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal int Content(int offset)
    {
        while (offset < source.Length)
        {
            var start = Spaces(offset);
            if (start < source.Length && source[start] is not ('#' or '\n' or '\r'))
            {
                if (source[start] == '\t')
                {
                    throw new FormatException("Tabs cannot indent YAML block values.");
                }

                return start;
            }

            offset = Next(End(start));
        }

        return offset;
    }

    /// <summary>Identifies the end of a block value on this line.</summary>
    internal bool IsEnd(int offset) => offset == source.Length || source[offset] is '\r' or '\n' or '#';

    /// <summary>Consumes trailing whitespace and a comment after a value.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal int Finish(int offset)
    {
        var start = offset;
        while (offset < source.Length && source[offset] is ' ' or '\t')
        {
            offset++;
        }

        if (!IsEnd(offset) || (offset == start && offset > 0 && offset < source.Length && source[offset] == '#' && !char.IsWhiteSpace(source[offset - 1])))
        {
            throw new FormatException("Unexpected text following a YAML value.");
        }

        return Content(Next(End(offset)));
    }
}
