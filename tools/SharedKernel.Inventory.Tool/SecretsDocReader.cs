using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>document</c> section of a secrets declaration.</summary>
internal static class SecretsDocReader
{
    /// <summary>Reads and validates the section.</summary>
    /// <param name="node">The section.</param>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid value.</exception>
    internal static SecretsDocSection Read(YamlValue node)
    {
        var fields = Fields(node, ["registry", "target", "begin", "end", "tables"], ["preamble", "empty"]);
        var (begin, end) = (Marker(fields["begin"]), Marker(fields["end"]));
        var preamble = fields.TryGetValue("preamble", out var lines) ? Items(lines).Select(Line).ToArray() : [];
        var tables = Items(fields["tables"]).Select(SecretsDocTableReader.Read).ToArray();
        var (registry, target) = (FileReference(fields["registry"]), FileReference(fields["target"]));
        if (begin == end || tables.Length == 0 || registry == target || preamble.Any(line => line.Trim() == begin || line.Trim() == end))
        {
            throw new FormatException("document needs two different markers, at least one table, a registry that is not its target, and a preamble without a marker.");
        }

        return new(registry, target, begin, end, preamble, fields.TryGetValue("empty", out var empty) ? Text(empty) : "-", tables);
    }

    private static string Marker(YamlValue value)
        => Text(value) is var text && text == text.Trim() ? text : throw new FormatException("A marker line has no white space at either end.");

    private static string Line(YamlValue value)
        => value is { Kind: YamlValueKind.Scalar, Tag: null, Anchor: null } && !value.Text.Any(char.IsControl) ? value.Text : throw new FormatException("A preamble line is one line of text.");

    /// <summary>Reads the registry file the declaration names, resolving the aliases it uses.</summary>
    /// <param name="text">The registry as text.</param>
    /// <exception cref="FormatException">The registry is not a mapping, or uses a tag or a merge key, which this reader does not interpret and so would silently ignore.</exception>
    internal static YamlValue Registry(string text)
    {
        var root = YamlDocument.ResolveAliases(YamlDocument.Read(text));
        Reject(root);
        return root.Kind == YamlValueKind.Mapping ? root : throw new FormatException("The registry is not a mapping.");
    }

    private static void Reject(YamlValue node)
    {
        if (node.Tag is not null || node.Entries.Any(static pair => pair.Key.Text == "<<" || pair.Key.Kind != YamlValueKind.Scalar))
        {
            throw new FormatException("The registry uses a tag, a merge key or a complex key, which the reference does not interpret.");
        }

        foreach (var child in node.Items.Concat(node.Entries.Select(static pair => pair.Value)))
        {
            Reject(child);
        }
    }
}
