using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a YAML document that holds Compose or catalog data, and says exactly which YAML feature the in-house reader cannot read instead of working around it.</summary>
internal static class ComposeYaml
{
    /// <summary>Reads exactly one document, resolves its aliases and refuses explicit tags and merge keys.</summary>
    /// <exception cref="FormatException">The text is not one document the in-house reader reads, or it uses a tag or a merge key.</exception>
    internal static YamlValue Parse(string text)
    {
        var root = YamlDocument.ResolveAliases(YamlDocument.Read(text));
        Refuse(root);
        return root;
    }

    /// <summary>Returns the value of <paramref name="key"/> in a mapping, or <see langword="null"/>.</summary>
    internal static YamlValue? Get(YamlValue map, string key)
        => map.Kind == YamlValueKind.Mapping ? map.Entries.FirstOrDefault(entry => entry.Key.Kind == YamlValueKind.Scalar && entry.Key.Text == key).Value : null;

    /// <summary>Returns whether the value is a YAML null: absent text, <c>~</c> or <c>null</c>.</summary>
    internal static bool IsNull(YamlValue? value)
        => value is null || (value.Kind == YamlValueKind.Scalar && value.IsPlain && value.Text is "" or "~" or "null" or "Null" or "NULL");

    /// <summary>Returns whether the value is truthy the way Compose treats a field: not null, not empty and not <c>false</c> or <c>0</c>.</summary>
    internal static bool IsSet(YamlValue? value)
        => value is not null && value.Kind switch
        {
            YamlValueKind.Mapping => value.Entries.Count > 0,
            YamlValueKind.Sequence => value.Items.Count > 0,
            _ => !IsNull(value) && !(value.IsPlain && value.Text is "false" or "False" or "FALSE" or "0")
        };

    /// <summary>Returns the offset's one-based line.</summary>
    internal static int Line(string text, int offset)
    {
        var line = 1;
        for (var index = 0; index < offset && index < text.Length; index++)
        {
            line += text[index] == '\n' ? 1 : 0;
        }

        return line;
    }

    private static void Refuse(YamlValue node)
    {
        if (node.Tag is not null)
        {
            throw new FormatException("The file uses an explicit YAML tag, which the in-house reader does not interpret.");
        }

        foreach (var (key, value) in node.Entries)
        {
            if (key.Kind == YamlValueKind.Scalar && key.IsPlain && key.Text == "<<")
            {
                throw new FormatException("The file uses a YAML merge key (<<), which the in-house reader leaves unresolved.");
            }

            Refuse(key);
            Refuse(value);
        }

        foreach (var item in node.Items)
        {
            Refuse(item);
        }
    }
}
