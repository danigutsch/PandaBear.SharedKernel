namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Reads one scalar, alias, or flow collection with its original source offsets.</summary>
internal sealed class YamlInlineReader(string source, int maximumDepth)
{
    /// <summary>Reads one value at the cursor and leaves the cursor just after its source text.</summary>
    public YamlValue Read(ref int offset, int parentIndent, int depth, bool key = false) =>
        Node(ref offset, parentIndent, depth, flow: false, key);

    private YamlValue Node(ref int offset, int parentIndent, int depth, bool flow, bool key = false)
    {
        CheckDepth(depth);
        var start = offset;
        var (tag, anchor) = YamlProperties.Read(source, ref offset);
        if (flow && (tag is not null || anchor is not null))
        {
            Separate(ref offset);
        }

        if (offset >= source.Length || YamlLineSeparation.IsBreak(source[offset]) || YamlLineSeparation.IsSpace(source[offset]))
        {
            throw new FormatException("Expected an inline YAML value.");
        }

        var value = source[offset] switch
        {
            '[' => Sequence(ref offset, depth),
            '{' => Mapping(ref offset, depth),
            '\'' or '"' => YamlQuotedScalar.Read(source, ref offset),
            '*' => Alias(ref offset),
            _ => YamlPlainScalar.Read(source, ref offset, parentIndent, flow, key)
        };
        return value.WithProperties(start, tag, anchor);
    }

    private YamlValue Sequence(ref int offset, int depth)
    {
        var start = offset++;
        List<YamlValue> items = [];
        Separate(ref offset);
        while (!Take(ref offset, ']'))
        {
            var item = Node(ref offset, -1, depth + 1, flow: true);
            Separate(ref offset);
            if (Take(ref offset, ':'))
            {
                YamlLineSeparation.CheckKey(source.AsSpan(item.Start, offset - 1 - item.Start));
                CheckKeyDepth(item, depth + 2);
                var value = MappingValue(ref offset, depth + 2, ']');
                item = new(YamlValueKind.Mapping, item.Start, value.End, isFlow: true) { Entries = [new(item, value)] };
            }

            items.Add(item);
            Separator(ref offset, ']');
        }

        return new(YamlValueKind.Sequence, start, offset, isFlow: true) { Items = items.AsReadOnly() };
    }

    private YamlValue Mapping(ref int offset, int depth)
    {
        var start = offset++;
        List<KeyValuePair<YamlValue, YamlValue>> entries = [];
        Separate(ref offset);
        while (!Take(ref offset, '}'))
        {
            var key = Node(ref offset, -1, depth + 1, flow: true, key: true);
            Separate(ref offset);
            var value = Empty(offset);
            if (Take(ref offset, ':'))
            {
                YamlLineSeparation.CheckKey(source.AsSpan(key.Start, offset - 1 - key.Start));
                value = MappingValue(ref offset, depth + 1, '}');
            }
            entries.Add(new(key, value));
            Separator(ref offset, '}');
        }

        return new(YamlValueKind.Mapping, start, offset, isFlow: true) { Entries = entries.AsReadOnly() };
    }

    private void CheckDepth(int depth)
    {
        if (depth > maximumDepth)
        {
            throw new FormatException("The YAML document exceeds the maximum nesting depth.");
        }
    }

    private void CheckKeyDepth(YamlValue key, int depth)
    {
        // WHY: A compact mapping becomes apparent only after its complete key has been read.
        CheckDepth(depth);
        foreach (var item in key.Items)
        {
            CheckKeyDepth(item, depth + 1);
        }

        foreach (var entry in key.Entries)
        {
            CheckKeyDepth(entry.Key, depth + 1);
            CheckKeyDepth(entry.Value, depth + 1);
        }
    }

    private YamlValue MappingValue(ref int offset, int depth, char end)
    {
        Separate(ref offset);
        return offset < source.Length && (source[offset] == end || source[offset] == ',')
            ? Empty(offset)
            : Node(ref offset, -1, depth, flow: true);
    }

    private static YamlValue Empty(int offset) => new(YamlValueKind.Scalar, offset, offset, isPlain: true);

    private YamlValue Alias(ref int offset)
    {
        var start = offset++;
        while (offset < source.Length && !YamlLineSeparation.IsSeparated(source, offset, flow: true) &&
            (source[offset] != ':' || !YamlLineSeparation.IsSeparated(source, offset + 1, flow: true)))
        {
            offset++;
        }

        if (offset == start + 1)
        {
            throw new FormatException("A YAML alias must name an anchor.");
        }

        return new(YamlValueKind.Alias, start, offset, source[(start + 1)..offset]);
    }

    private void Separator(ref int offset, char end)
    {
        Separate(ref offset);
        if (offset < source.Length && source[offset] == end)
        {
            return;
        }

        if (!Take(ref offset, ','))
        {
            throw new FormatException("Expected a delimiter in the YAML flow collection.");
        }

        Separate(ref offset);
    }

    private bool Take(ref int offset, char wanted)
    {
        if (offset == source.Length || source[offset] != wanted)
        {
            return false;
        }

        offset++;
        return true;
    }

    private void Separate(ref int offset)
    {
        while (offset < source.Length)
        {
            if (YamlLineSeparation.IsSpace(source[offset]) || YamlLineSeparation.IsBreak(source[offset]))
            {
                offset++;
                continue;
            }

            if (YamlLineSeparation.IsDocumentMarker(source, offset))
            {
                throw new FormatException("A document boundary interrupts the YAML flow collection.");
            }

            if (source[offset] != '#')
            {
                return;
            }

            if (offset == 0 || !char.IsWhiteSpace(source[offset - 1]))
            {
                throw new FormatException("A YAML comment must be separated from its value.");
            }

            while (offset < source.Length && !YamlLineSeparation.IsBreak(source[offset]))
            {
                offset++;
            }
        }
    }
}
