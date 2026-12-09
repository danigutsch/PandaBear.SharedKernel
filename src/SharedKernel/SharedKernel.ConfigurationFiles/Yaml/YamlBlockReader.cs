namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Parses indentation-based structures and delegates individual inline values.</summary>
internal sealed class YamlBlockReader(string source, int maximumDepth)
{
    private readonly YamlLines lines = new(source);
    private readonly YamlInlineReader inline = new(source, maximumDepth);
    private int next;

    /// <summary>Reads exactly one root and optional document boundary markers.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal YamlValue Read()
    {
        next = lines.Content((source.Length > 0 && source[0] == '\uFEFF') ? 1 : 0);
        var blockRoot = true;
        if (Marker("---"))
        {
            next = Horizontal(next + 3);
            blockRoot = lines.IsEnd(next);
            if (blockRoot)
            {
                next = lines.Finish(next);
            }
        }

        if (next == source.Length || Marker("---") || Marker("..."))
        {
            throw new FormatException("Expected a YAML root value.");
        }

        var root = Node(-1, 0, allowCollection: blockRoot);
        if (Marker("..."))
        {
            next = lines.Finish(next + 3);
        }

        return next == source.Length ? root : throw new FormatException("Expected a single complete YAML document.");
    }

    private YamlValue Node(int parentIndent, int depth, bool allowCollection, bool allowIndentless = false)
    {
        if (depth > maximumDepth)
        {
            throw new FormatException("The YAML document exceeds the maximum nesting depth.");
        }

        if (allowCollection && !Dash() && IsMappingKey())
        {
            return Mapping(lines.Column(next), depth);
        }

        var start = next;
        var (tag, anchor) = YamlProperties.Read(source, ref next);
        if (lines.IsEnd(next))
        {
            next = lines.Finish(next);
            var nested = HasChild(parentIndent, allowIndentless)
                ? Node(parentIndent, depth + 1, allowCollection: true)
                : new YamlValue(YamlValueKind.Scalar, start, start, isPlain: true);
            return nested.WithProperties(start, tag, anchor);
        }

        YamlValue value;
        if (allowCollection && Dash())
        {
            if (start != next)
            {
                throw new FormatException("A block sequence needs a separate line after its properties.");
            }

            value = Sequence(lines.Column(next), depth);
        }
        else if (source[next] is '|' or '>')
        {
            value = YamlBlockScalar.Read(source, lines, ref next, parentIndent);
        }
        else
        {
            value = inline.Read(ref next, parentIndent, depth);
            next = lines.Finish(next);
        }

        return value.WithProperties(start, tag, anchor);
    }

    private YamlValue Mapping(int indent, int depth)
    {
        var start = next;
        List<KeyValuePair<YamlValue, YamlValue>> entries = [];
        do
        {
            var key = inline.Read(ref next, indent, depth + 1, key: true);
            next = Horizontal(next);
            YamlLineSeparation.CheckKey(source.AsSpan(key.Start, next - key.Start));
            if (!Indicator(':'))
            {
                throw new FormatException("Expected a YAML mapping separator.");
            }

            next = Horizontal(next + 1);
            entries.Add(new(key, Child(indent, depth + 1, sequenceItem: false)));
        }
        while (AtIndent(indent) && !Dash() && IsMappingKey());

        return new(YamlValueKind.Mapping, start, entries[^1].Value.End) { Entries = entries.AsReadOnly() };
    }

    private YamlValue Sequence(int indent, int depth)
    {
        var start = next;
        List<YamlValue> items = [];
        do
        {
            next = Horizontal(next + 1);
            items.Add(Child(indent, depth + 1, sequenceItem: true));
        }
        while (AtIndent(indent) && Dash());

        return new(YamlValueKind.Sequence, start, items[^1].End) { Items = items.AsReadOnly() };
    }

    private YamlValue Child(int indent, int depth, bool sequenceItem)
    {
        if (!lines.IsEnd(next))
        {
            return Node(indent, depth, allowCollection: sequenceItem, allowIndentless: !sequenceItem);
        }

        var end = next;
        next = lines.Finish(next);
        return HasChild(indent, allowIndentless: !sequenceItem)
            ? Node(indent, depth, allowCollection: true)
            : new(YamlValueKind.Scalar, end, end, isPlain: true);
    }

    private bool IsMappingKey()
    {
        if (source[next] is '|' or '>' or '[' or '{' || !source.AsSpan(next, lines.End(next) - next).Contains(':'))
        {
            return false;
        }

        var offset = next;
        inline.Read(ref offset, lines.Column(next), 0, key: true);
        offset = Horizontal(offset);
        return offset < source.Length && source[offset] == ':' && Separated(offset + 1);
    }

    private bool HasChild(int indent, bool allowIndentless) =>
        next < source.Length && !Marker("---") && !Marker("...") &&
        (lines.Column(next) > indent || (allowIndentless && AtIndent(indent) && Dash()));

    private bool AtIndent(int indent) => next < source.Length && lines.Column(next) == indent && !Marker("---") && !Marker("...");

    private bool Marker(string spelling) => next < source.Length && lines.Column(next) == 0 &&
        source.AsSpan(next).StartsWith(spelling, StringComparison.Ordinal) && Separated(next + spelling.Length);

    private bool Dash() => Indicator('-');

    private bool Indicator(char symbol) => next < source.Length && source[next] == symbol && Separated(next + 1);

    private bool Separated(int offset) => YamlLineSeparation.IsSeparated(source, offset, flow: false);

    private int Horizontal(int offset)
    {
        while (offset < source.Length && source[offset] is ' ' or '\t')
        {
            offset++;
        }

        return offset;
    }
}
