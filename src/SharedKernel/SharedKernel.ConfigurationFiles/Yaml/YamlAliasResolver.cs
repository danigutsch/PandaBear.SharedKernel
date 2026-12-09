namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Resolves previously completed anchors while accounting for the logical size of each use.</summary>
internal sealed class YamlAliasResolver(int maximumDepth)
{
    private const int MaximumSize = 1_048_576;
    private readonly Dictionary<string, (YamlValue Value, int Size, int Height)> anchors = new(StringComparer.Ordinal);

    /// <summary>Returns an immutable graph whose complete traversal fits the node, text, and depth budgets.</summary>
    internal YamlValue Resolve(YamlValue root) => Visit(root, 0).Value;

    private (YamlValue Value, int Size, int Height) Visit(YamlValue node, int depth)
    {
        if (depth > maximumDepth)
        {
            throw new FormatException("The resolved YAML data exceeds the maximum nesting depth.");
        }

        if (node.Kind == YamlValueKind.Alias)
        {
            if (!anchors.TryGetValue(node.Text, out var saved) || depth + saved.Height > maximumDepth)
            {
                throw new FormatException("The YAML alias has no completed target within the nesting limit.");
            }

            return saved;
        }

        var size = 1 + node.Text.Length + (node.Anchor?.Length ?? 0) + (node.Tag?.Length ?? 0);
        var height = 0;
        var value = node.Kind switch
        {
            YamlValueKind.Mapping => Mapping(node, depth, ref size, ref height),
            YamlValueKind.Sequence => Sequence(node, depth, ref size, ref height),
            _ => node
        };
        if (size > MaximumSize)
        {
            throw new FormatException("The resolved YAML data exceeds the maximum logical size.");
        }

        var result = (value, size, height);
        if (node.Anchor is not null)
        {
            anchors[node.Anchor] = result;
        }

        return result;
    }

    private YamlValue Mapping(YamlValue node, int depth, ref int size, ref int height)
    {
        List<KeyValuePair<YamlValue, YamlValue>> entries = new(node.Entries.Count);
        foreach (var entry in node.Entries)
        {
            var key = Child(entry.Key, depth, ref size, ref height);
            var value = Child(entry.Value, depth, ref size, ref height);
            entries.Add(new(key, value));
        }

        return new YamlValue(node.Kind, node.Start, node.End, isFlow: node.IsFlow) { Entries = entries.AsReadOnly() }
            .WithProperties(node.Start, node.Tag, node.Anchor);
    }

    private YamlValue Sequence(YamlValue node, int depth, ref int size, ref int height)
    {
        List<YamlValue> items = new(node.Items.Count);
        foreach (var item in node.Items)
        {
            items.Add(Child(item, depth, ref size, ref height));
        }

        return new YamlValue(node.Kind, node.Start, node.End, isFlow: node.IsFlow) { Items = items.AsReadOnly() }
            .WithProperties(node.Start, node.Tag, node.Anchor);
    }

    private YamlValue Child(YamlValue child, int depth, ref int size, ref int height)
    {
        var resolved = Visit(child, depth + 1);
        size += resolved.Size;
        if (size > MaximumSize)
        {
            throw new FormatException("The resolved YAML data exceeds the maximum logical size.");
        }

        height = Math.Max(height, resolved.Height + 1);
        return resolved.Value;
    }
}
