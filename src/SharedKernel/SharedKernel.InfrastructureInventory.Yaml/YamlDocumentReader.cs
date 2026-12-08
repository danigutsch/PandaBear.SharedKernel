using System.Text.Json.Nodes;
using SharpYaml;
using SharpYaml.Events;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads untyped mappings, sequences, and scalar text without invoking object deserialization.</summary>
internal static class YamlDocumentReader
{
    private const int MaximumDepth = 32;

    /// <summary>Parses one bounded YAML document and rejects ambiguous constructs.</summary>
    internal static JsonNode Read(string yaml)
    {
        using var input = new StringReader(yaml);
        var reader = new EventReader(Parser.CreateParser(input, MaximumDepth));
        reader.Expect<StreamStart>();
        reader.Expect<DocumentStart>();
        var root = ReadNode(reader, 0);
        reader.Expect<DocumentEnd>();
        reader.Expect<StreamEnd>();
        return root;
    }

    private static JsonNode ReadNode(EventReader reader, int depth)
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
                return JsonValue.Create(ReadText(reader));
            case MappingStart:
                return ReadMapping(reader, depth);
            case SequenceStart:
                reader.Expect<SequenceStart>();
                var sequence = new JsonArray();
                while (!reader.Accept<SequenceEnd>())
                {
                    sequence.Add(ReadNode(reader, depth + 1));
                }

                reader.Expect<SequenceEnd>();
                return sequence;
            default:
                throw new FormatException("Unexpected inventory YAML value.");
        }
    }

    private static JsonObject ReadMapping(EventReader reader, int depth)
    {
        reader.Expect<MappingStart>();
        var mapping = new JsonObject();
        while (!reader.Accept<MappingEnd>())
        {
            var key = ReadText(reader);
            if (string.IsNullOrWhiteSpace(key) || key == "<<" || mapping.ContainsKey(key))
            {
                throw new FormatException("Inventory mapping keys must be unique, nonempty names. Merge keys are unsupported.");
            }

            mapping.Add(key, ReadNode(reader, depth + 1));
        }

        reader.Expect<MappingEnd>();
        return mapping;
    }

    private static string ReadText(EventReader reader)
    {
        var scalar = reader.Expect<Scalar>();
        if (scalar.Anchor is not null || scalar.Tag is not null)
        {
            throw new FormatException("Inventory scalars cannot have an anchor or tag.");
        }

        var text = scalar.Value;
        if (scalar.Style == ScalarStyle.Plain && text is "" or "~" or "null" or "Null" or "NULL")
        {
            throw new FormatException("Inventory values cannot be null.");
        }

        return text;
    }
}
