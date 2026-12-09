using System.Text;
using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Traverses one native variable mapping and replaces only explicit site reference nodes.</summary>
internal sealed class VariableDocument(Inventory inventory, string source)
{
    private const int MaximumCharacters = 1_048_576;
    private readonly StringBuilder output = new();
    private readonly Dictionary<string, (int Size, MergeShape Shape)> anchors = new(StringComparer.Ordinal);
    private int expandedSize;
    private int copied;

    /// <summary>Renders the original document with its typed site references resolved.</summary>
    /// <exception cref="FormatException">The input is unsupported or references undeclared site data.</exception>
    internal static string Render(Inventory inventory, string source)
    {
        if (source.Length > MaximumCharacters)
        {
            throw new FormatException("The variable document exceeds the size limit.");
        }

        var root = YamlDocument.Read(source);
        if (root.Kind != YamlValueKind.Mapping)
        {
            throw new FormatException("A variable document must contain one YAML mapping.");
        }

        var document = new VariableDocument(inventory, source);
        document.ReadValue(root);
        document.Append(source.AsSpan(document.copied));
        if (document.output.Length > 0 && document.output[^1] != '\n')
        {
            document.Append("\n");
        }

        return document.output.ToString();
    }

    private MergeShape ReadValue(YamlValue node)
    {
        if (node.Kind == YamlValueKind.Alias)
        {
            if (!anchors.TryGetValue(node.Text, out var saved))
            {
                throw new FormatException("An alias must refer to an earlier complete variable value.");
            }

            CountExpanded(saved.Size);
            return saved.Shape;
        }

        var startSize = expandedSize;
        CountExpanded(1);
        if (node.Tag is not null)
        {
            if (node.Anchor is not null)
            {
                throw new FormatException("Place an anchor on a native variable value instead of a site reference.");
            }

            Replace(node);
            return MergeShape.Other;
        }

        var shape = ReadNativeValue(node);
        if (node.Anchor is not null && !anchors.TryAdd(node.Anchor, (expandedSize - startSize, shape)))
        {
            throw new FormatException("Variable anchors must have distinct names.");
        }

        return shape;
    }

    private MergeShape ReadNativeValue(YamlValue node)
    {
        switch (node.Kind)
        {
            case YamlValueKind.Scalar:
                CountExpanded(node.Text.Length);
                return MergeShape.Other;
            case YamlValueKind.Sequence:
                var mappingsOnly = true;
                foreach (var item in node.Items)
                {
                    mappingsOnly &= ReadValue(item) == MergeShape.Mapping;
                }

                return mappingsOnly ? MergeShape.MappingSequence : MergeShape.Other;
            case YamlValueKind.Mapping:
                ReadMapping(node);
                return MergeShape.Mapping;
            default:
                throw new FormatException("Unsupported variable document node.");
        }
    }

    private void ReadMapping(YamlValue node)
    {
        var names = new HashSet<(string Key, bool Merge)>();
        foreach (var (keyNode, value) in node.Entries)
        {
            var key = Text(keyNode);
            var merge = keyNode.IsPlain && key == "<<";
            CountExpanded(key.Length);
            if (!names.Add((key, merge)))
            {
                throw new FormatException("Variable mapping keys must be distinct and explicit.");
            }

            if (ReadValue(value) == MergeShape.Other && merge)
            {
                throw new FormatException("A YAML merge requires a mapping or a sequence of mappings.");
            }
        }
    }

    private void Replace(YamlValue node)
    {
        Append(source.AsSpan(copied, node.Start - copied));
        copied = node.End;
        if (node.Tag == "!site/members" && node.Kind == YamlValueKind.Scalar)
        {
            Append("[");
            var separator = string.Empty;
            foreach (var member in VariableReferences.Members(inventory, node.Text))
            {
                Append(separator);
                AppendQuoted(member);
                separator = ",";
            }

            Append("]");
            return;
        }

        if (node.Tag is not ("!site/fact" or "!site/address") || node.Kind != YamlValueKind.Sequence || !node.IsFlow || node.Items.Count != 2)
        {
            throw new FormatException("Use a supported site reference with a flow pair [host, field].");
        }

        AppendQuoted(VariableReferences.HostValue(inventory, Text(node.Items[0]), Text(node.Items[1]), node.Tag));
    }

    private static string Text(YamlValue node)
    {
        if (node.Kind != YamlValueKind.Scalar || node.Anchor is not null || node.Tag is not null || string.IsNullOrWhiteSpace(node.Text))
        {
            throw new FormatException("Expected a nonempty variable key or reference identifier.");
        }

        return node.Text;
    }

    private void AppendQuoted(string text)
    {
        CountExpanded(text.Length);
        Append("\"");
        foreach (var character in text)
        {
            switch (character)
            {
                case '"':
                    Append("\\\"");
                    break;
                case '\\':
                    Append("\\\\");
                    break;
                default:
                    if (char.IsControl(character) || character is '\u2028' or '\u2029' or '\uFFFE' or '\uFFFF')
                    {
                        Append("\\u" + ((int)character).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        if (output.Length == MaximumCharacters)
                        {
                            throw new FormatException("The rendered variable document exceeds the size limit.");
                        }

                        output.Append(character);
                    }

                    break;
            }
        }

        Append("\"");
    }

    private void CountExpanded(int amount)
    {
        if (amount > MaximumCharacters - expandedSize)
        {
            throw new FormatException("The expanded variable document exceeds the size limit.");
        }

        expandedSize += amount;
    }

    private void Append(ReadOnlySpan<char> text)
    {
        if (text.Length > MaximumCharacters - output.Length)
        {
            throw new FormatException("The rendered variable document exceeds the size limit.");
        }

        output.Append(text);
    }
}
