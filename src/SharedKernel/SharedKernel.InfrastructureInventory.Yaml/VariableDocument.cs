using System.Net;
using System.Text;
using System.Globalization;
using SharpYaml;
using SharpYaml.Events;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Traverses one native variable mapping and replaces only explicit site reference nodes.</summary>
internal sealed class VariableDocument(Inventory inventory, string source, EventReader reader)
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

        using var input = new StringReader(source);
        var reader = new EventReader(Parser.CreateParser(input, 32));
        reader.Expect<StreamStart>();
        reader.Expect<DocumentStart>();
        if (!reader.Accept<MappingStart>())
        {
            throw new FormatException("A variable document must contain one YAML mapping.");
        }

        var document = new VariableDocument(inventory, source, reader);
        document.ReadValue();
        reader.Expect<DocumentEnd>();
        reader.Expect<StreamEnd>();
        document.Append(source.AsSpan(document.copied));
        if (document.output.Length > 0 && document.output[^1] != '\n')
        {
            document.Append("\n");
        }

        return document.output.ToString();
    }

    private MergeShape ReadValue()
    {
        if (reader.Accept<AnchorAlias>())
        {
            var alias = reader.Expect<AnchorAlias>().Value;
            if (!anchors.TryGetValue(alias, out var saved))
            {
                throw new FormatException("An alias must refer to an earlier complete variable value.");
            }

            CountExpanded(saved.Size);
            return saved.Shape;
        }

        if (reader.Parser.Current is not NodeEvent node)
        {
            throw new FormatException("Expected a variable document value.");
        }

        var anchor = node.Anchor;
        var startSize = expandedSize;
        CountExpanded(1);
        if (node.Tag is not null)
        {
            if (anchor is not null)
            {
                throw new FormatException("Place an anchor on a native variable value instead of a site reference.");
            }

            Replace(node.Tag, node.Start.Index);
            return MergeShape.Other;
        }

        var shape = ReadNativeValue(node);
        if (anchor is not null && !anchors.TryAdd(anchor, (expandedSize - startSize, shape)))
        {
            throw new FormatException("Variable anchors must have distinct names.");
        }

        return shape;
    }

    private MergeShape ReadNativeValue(NodeEvent node)
    {
        switch (node)
        {
            case Scalar:
                CountExpanded(reader.Expect<Scalar>().Value.Length);
                return MergeShape.Other;
            case SequenceStart:
                reader.Expect<SequenceStart>();
                var mappingsOnly = true;
                while (!reader.Accept<SequenceEnd>())
                {
                    var item = ReadValue();
                    mappingsOnly &= item == MergeShape.Mapping;
                }

                reader.Expect<SequenceEnd>();
                return mappingsOnly ? MergeShape.MappingSequence : MergeShape.Other;
            case MappingStart:
                ReadMapping();
                return MergeShape.Mapping;
            default:
                throw new FormatException("Unsupported variable document node.");
        }
    }

    private void ReadMapping()
    {
        reader.Expect<MappingStart>();
        var names = new HashSet<(string Key, bool Merge)>();
        while (!reader.Accept<MappingEnd>())
        {
            var merge = reader.Parser.Current is Scalar { Style: ScalarStyle.Plain, Value: "<<" };
            var key = Text();
            CountExpanded(key.Length);
            if (!names.Add((key, merge)))
            {
                throw new FormatException("Variable mapping keys must be distinct and explicit.");
            }

            var value = ReadValue();
            if (merge && value == MergeShape.Other)
            {
                throw new FormatException("A YAML merge requires a mapping or a sequence of mappings.");
            }
        }

        reader.Expect<MappingEnd>();
    }

    private void Replace(string tag, int start)
    {
        Append(source.AsSpan(copied, start - copied));
        if (tag == "!site/members" && reader.Accept<Scalar>())
        {
            var scalar = reader.Expect<Scalar>();
            copied = scalar.End.Index;
            var role = scalar.Value;
            if (!inventory.Roles.Any(item => item.Id == role))
            {
                throw new FormatException("The variable document references an undeclared role.");
            }

            var members = inventory.Hosts.Where(host => host.RoleIds.Contains(role, StringComparer.Ordinal))
                .Select(static host => host.Id).Order(StringComparer.Ordinal);
            Append("[");
            var separator = string.Empty;
            foreach (var member in members)
            {
                Append(separator);
                AppendQuoted(member);
                separator = ",";
            }

            Append("]");
            return;
        }

        if (tag is not ("!site/fact" or "!site/address") || !reader.Accept<SequenceStart>())
        {
            throw new FormatException("Expected a supported site reference in the variable document.");
        }

        if (reader.Expect<SequenceStart>().Style != YamlStyle.Flow)
        {
            throw new FormatException("Use a flow pair [host, field] for a site reference.");
        }

        var hostId = Text();
        var field = Text();
        copied = reader.Expect<SequenceEnd>().End.Index;
        var host = inventory.Hosts.FirstOrDefault(item => item.Id == hostId)
            ?? throw new FormatException("The variable document references an undeclared host.");
        if (tag == "!site/fact")
        {
            if (!host.HardwareFacts.TryGetValue(field, out var fact))
            {
                throw new FormatException("The variable document references an undeclared hardware fact.");
            }

            AppendQuoted(fact);
        }
        else
        {
            var addresses = host.Addresses.Where(item => item.NetworkId == field).Take(2).ToArray();
            if (addresses.Length != 1 || !IPAddress.TryParse(addresses[0].Value, out var address))
            {
                throw new FormatException("The address reference needs exactly one IP address on its network.");
            }

            AppendQuoted(address.ToString());
        }
    }

    private string Text()
    {
        var text = reader.Expect<Scalar>();
        if (text.Anchor is not null || text.Tag is not null || string.IsNullOrWhiteSpace(text.Value))
        {
            throw new FormatException("Expected a nonempty variable key or reference identifier.");
        }

        return text.Value;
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
