using System.Text;

namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Reads plain scalars and folds continuation lines within their owning block or flow collection.</summary>
internal static class YamlPlainScalar
{
    /// <summary>Reads a plain scalar without consuming its following key or collection delimiter.</summary>
    internal static YamlValue Read(string source, ref int offset, int parentIndent, bool flow, bool key)
    {
        var start = offset;
        CheckStart(source, start, flow);
        var text = new StringBuilder();
        var line = start;
        while (true)
        {
            var end = LineEnd(source, line, flow);
            offset = end;
            while (offset > line && YamlLineSeparation.IsSpace(source[offset - 1]))
            {
                offset--;
            }

            text.Append(source.AsSpan(line, offset - line));
            if (key || end == source.Length || !YamlLineSeparation.IsBreak(source[end]))
            {
                break;
            }

            line = YamlLineSeparation.FollowingContent(source, end, out var breaks, out var indent);
            if (line == source.Length || (!flow && indent <= parentIndent) || source[line] == '#' ||
                (flow && YamlLineSeparation.IsFlowIndicator(source[line])) || YamlLineSeparation.IsDocumentMarker(source, line))
            {
                break;
            }

            if (source[line] == ':' && YamlLineSeparation.IsSeparated(source, line + 1, flow))
            {
                break;
            }

            text.Append(breaks == 1 ? ' ' : '\n', Math.Max(1, breaks - 1));
        }

        return new(YamlValueKind.Scalar, start, offset, text.ToString(), isPlain: true);
    }

    private static void CheckStart(string source, int start, bool flow)
    {
        var first = source[start];
        const string reserved = ",[]{}#&*!|>'\"%@`";
        if (reserved.AsSpan().Contains(first) ||
            (first is '-' or '?' or ':' && YamlLineSeparation.IsSeparated(source, start + 1, flow)))
        {
            throw new FormatException("The plain YAML scalar begins with a reserved indicator.");
        }
    }

    private static int LineEnd(string source, int start, bool flow)
    {
        var index = start;
        while (index < source.Length)
        {
            var value = source[index];
            if (YamlLineSeparation.IsBreak(value) || (flow && YamlLineSeparation.IsFlowIndicator(value)) ||
                (value == '#' && index > start && YamlLineSeparation.IsSpace(source[index - 1])) ||
                (value == ':' && YamlLineSeparation.IsSeparated(source, index + 1, flow)))
            {
                break;
            }

            index++;
        }

        return index;
    }
}
