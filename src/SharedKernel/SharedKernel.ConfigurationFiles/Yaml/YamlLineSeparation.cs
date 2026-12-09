namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Recognizes separation and document boundaries while folding multiline flow scalars.</summary>
internal static class YamlLineSeparation
{
    /// <summary>Checks the source span preceding the separator of an implicit YAML mapping key.</summary>
    /// <exception cref="FormatException">The key crosses a line or exceeds 1,024 Unicode characters.</exception>
    internal static void CheckKey(ReadOnlySpan<char> source)
    {
        if (source.ContainsAny('\r', '\n'))
        {
            throw new FormatException("An implicit YAML key must fit on one source line.");
        }

        if (source.Length > 1024)
        {
            var characters = 0;
            foreach (var _ in source.EnumerateRunes())
            {
                if (++characters > 1024)
                {
                    throw new FormatException("A YAML mapping separator must follow within 1,024 characters.");
                }
            }
        }
    }

    /// <summary>Recognizes a source line break.</summary>
    internal static bool IsBreak(char value) => value is '\n' or '\r';

    /// <summary>Recognizes horizontal YAML separation.</summary>
    internal static bool IsSpace(char value) => value is ' ' or '\t';

    /// <summary>Recognizes punctuation that delimits a flow collection.</summary>
    internal static bool IsFlowIndicator(char value) => value is ',' or '[' or ']' or '{' or '}';

    /// <summary>Determines whether an indicator is followed by separation or a flow delimiter.</summary>
    internal static bool IsSeparated(string source, int index, bool flow)
    {
        return index == source.Length || IsSpace(source[index]) || IsBreak(source[index]) || (flow && IsFlowIndicator(source[index]));
    }

    /// <summary>Recognizes a stream marker at the beginning of a physical line.</summary>
    internal static bool IsDocumentMarker(string source, int index)
    {
        if (index > 0 && !IsBreak(source[index - 1]))
        {
            return false;
        }

        var rest = source.AsSpan(index);
        return (rest.StartsWith("---", StringComparison.Ordinal) || rest.StartsWith("...", StringComparison.Ordinal)) &&
            IsSeparated(source, index + 3, false);
    }

    /// <summary>Skips line breaks and indentation, returning the next content offset and preserved blank-line count.</summary>
    internal static int FollowingContent(string source, int index, out int breaks, out int indentation)
    {
        breaks = 0;
        indentation = 0;
        while (index < source.Length && IsBreak(source[index]))
        {
            if (source[index++] == '\r' && index < source.Length && source[index] == '\n')
            {
                index++;
            }

            breaks++;
            var start = index;
            while (index < source.Length && source[index] == ' ')
            {
                index++;
            }

            indentation = index - start;
            while (index < source.Length && IsSpace(source[index]))
            {
                index++;
            }
        }

        return index;
    }
}
