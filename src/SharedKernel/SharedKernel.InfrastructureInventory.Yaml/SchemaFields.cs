using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the scalar, sequence and mapping shapes shared by site declarations.</summary>
internal static class SchemaFields
{
    /// <summary>Reads an unsigned decimal integer representable as an Int32.</summary>
    /// <exception cref="FormatException">The field cannot be parsed as an integer.</exception>
    internal static int Integer(JsonObject mapping, string field)
        => int.TryParse(Text(mapping[field], field), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"Expected an integer for {field}.");

    /// <summary>Requires precisely the named fields in a mapping.</summary>
    /// <exception cref="FormatException">The mapping or an expected field is missing, or a field is unknown.</exception>
    internal static JsonObject Fields(JsonNode? node, string location, params ReadOnlySpan<string> names)
    {
        if (node is not JsonObject mapping)
        {
            throw new FormatException($"Expected a mapping for {location}.");
        }

        foreach (var name in names)
        {
            if (!mapping.ContainsKey(name))
            {
                throw new FormatException($"The {location} mapping requires the {name} field.");
            }
        }

        if (mapping.Count != names.Length)
        {
            throw new FormatException($"Unknown field in the {location} mapping.");
        }

        return mapping;
    }

    /// <summary>Reads the items in a required sequence.</summary>
    /// <exception cref="FormatException">The specified field is not a sequence.</exception>
    internal static T[] Sequence<T>(JsonObject mapping, string name, Func<JsonNode?, T> read)
        => mapping[name] is JsonArray values
            ? values.Select(read).ToArray()
            : throw new FormatException($"Expected a sequence for {name}.");

    /// <summary>Reads a required scalar.</summary>
    /// <exception cref="FormatException">The specified field is not scalar text.</exception>
    internal static string Text(JsonNode? node, string field)
        => node is JsonValue scalar && scalar.TryGetValue<string>(out var value)
            ? value
            : throw new FormatException($"Expected scalar text for {field}.");
}
