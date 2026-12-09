using System.Text.Json.Nodes;
using SharpYaml;
using SharpYaml.Events;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads untyped mappings, sequences, and scalar text without invoking object deserialization.</summary>
internal static class YamlDocumentReader
{
    private const int MaximumDepth = 32;

    /// <summary>Parses one bounded YAML document and rejects ambiguous constructs.</summary>
    /// <exception cref="FormatException">The document has no root value or uses an unsupported shape.</exception>
    internal static JsonNode Read(string yaml, bool allowNullValues = false)
    {
        using var input = new StringReader(yaml);
        var reader = new EventReader(Parser.CreateParser(input, MaximumDepth));
        reader.Expect<StreamStart>();
        reader.Expect<DocumentStart>();
        var root = ReadNode(reader, 0, allowNullValues) ?? throw new FormatException("The document must have a root value.");
        reader.Expect<DocumentEnd>();
        reader.Expect<StreamEnd>();
        return root;
    }

    private static JsonNode? ReadNode(EventReader reader, int depth, bool allowNullValues)
    {
        if (depth > MaximumDepth)
        {
            throw new FormatException("The inventory exceeds the maximum YAML nesting depth.");
        }

        if (reader.Parser.Current is not NodeEvent node || node.Anchor is not null || node.Tag is not null)
        {
            throw new FormatException("Inventory values must be ordinary scalars, mappings or sequences.");
        }

        switch (node)
        {
            case Scalar:
                return JsonValue.Create(ReadText(reader, allowNullValues));
            case MappingStart:
                return ReadMapping(reader, depth, allowNullValues);
            case SequenceStart:
                reader.Expect<SequenceStart>();
                var sequence = new JsonArray();
                while (!reader.Accept<SequenceEnd>())
                {
                    sequence.Add(ReadNode(reader, depth + 1, allowNullValues));
                }

                reader.Expect<SequenceEnd>();
                return sequence;
            default:
                throw new FormatException("Unexpected inventory YAML value.");
        }
    }

    private static JsonObject ReadMapping(EventReader reader, int depth, bool allowNullValues)
    {
        reader.Expect<MappingStart>();
        var mapping = new JsonObject();
        while (!reader.Accept<MappingEnd>())
        {
            var key = ReadText(reader, false);
            if (string.IsNullOrWhiteSpace(key) || key == "<<" || mapping.ContainsKey(key))
            {
                throw new FormatException("Inventory mapping keys must be unique, nonempty names. Merge keys are unsupported.");
            }

            mapping.Add(key, ReadNode(reader, depth + 1, allowNullValues));
        }

        reader.Expect<MappingEnd>();
        return mapping;
    }

    private static string? ReadText(EventReader reader, bool allowNullValues)
    {
        var scalar = reader.Expect<Scalar>();
        if (scalar.Anchor is not null || scalar.Tag is not null)
        {
            throw new FormatException("Inventory scalars cannot have an anchor or tag.");
        }

        var text = scalar.Value;
        if (scalar.Style == ScalarStyle.Plain && text is "" or "~" or "null" or "Null" or "NULL")
        {
            return allowNullValues ? null : throw new FormatException("Inventory values cannot be null.");
        }

        return text;
    }
}
