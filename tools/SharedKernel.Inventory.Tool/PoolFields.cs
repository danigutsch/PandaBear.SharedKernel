using System.Globalization;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the fields used by TrueNAS pool and disk queries, keeping unsigned GUIDs exact.</summary>
internal static class PoolFields
{
    /// <summary>Reads an optional field from an object.</summary>
    /// <exception cref="InvalidDataException">The supplied record is not an object.</exception>
    internal static JsonElement Get(JsonElement element, string field)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return default;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("A storage snapshot record must be an object.");
        }

        return element.TryGetProperty(field, out var value) ? value : default;
    }

    /// <summary>Reads an optional nonempty text field.</summary>
    /// <exception cref="InvalidDataException">The field is present with a non-text value.</exception>
    internal static string? Text(JsonElement record, string field)
    {
        var value = Get(record, field);
        return value.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => null,
            JsonValueKind.String => value.GetString() is { Length: > 0 } text ? text : null,
            _ => throw new InvalidDataException($"The storage field '{field}' must be text.")
        };
    }

    /// <summary>Reads a required nonempty text field.</summary>
    /// <exception cref="InvalidDataException">The field is missing or empty.</exception>
    internal static string Required(JsonElement record, string field)
        => Text(record, field) ?? throw new InvalidDataException($"The storage field '{field}' must contain text.");

    /// <summary>Reads a pool GUID from decimal text or an exact unsigned JSON integer.</summary>
    /// <exception cref="InvalidDataException">The field cannot be read as an unsigned decimal GUID.</exception>
    internal static string? GuidValue(JsonElement record, string field)
    {
        var value = Get(record, field);
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number))
        {
            return number.ToString(CultureInfo.InvariantCulture);
        }

        var text = Text(record, field);
        return ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? text : throw new InvalidDataException("The pool GUID must be an unsigned integer or decimal string.");
    }

    /// <summary>Reads an array of native records.</summary>
    /// <exception cref="InvalidDataException">A required array is absent or malformed.</exception>
    internal static JsonElement[] Items(JsonElement record, string field, bool optional = false)
    {
        var value = Get(record, field);
        if (optional && value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return [];
        }

        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()]
            : throw new InvalidDataException($"The storage field '{field}' must be an array.");
    }
}
