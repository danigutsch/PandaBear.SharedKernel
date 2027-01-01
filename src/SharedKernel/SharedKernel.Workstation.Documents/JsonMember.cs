using System.Text.Json;

namespace SharedKernel.Workstation.Documents;

/// <summary>Finds a member of a JSON object without a copy of its text.</summary>
internal static class JsonMember
{
    /// <summary>
    /// Returns where the value at a path of member names with <c>.</c> between them is. The text is a JSON object, and no object in it repeats a
    /// name, which the decryption checked.
    /// </summary>
    public static Range? Find(ReadOnlySpan<byte> json, string path)
    {
        var (start, end) = (0, json.Length);
        foreach (var name in path.Split('.'))
        {
            if (Value(json[start..end], name) is not { } range)
            {
                return null;
            }

            (start, end) = (start + range.Start.Value, start + range.End.Value);
        }

        return start..end;
    }

    /// <summary>Returns where the value of a member is, or <see langword="null"/> when the text has none or is no object.</summary>
    private static Range? Value(ReadOnlySpan<byte> json, string name)
    {
        Utf8JsonReader reader = new(json);
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isMember = reader.ValueTextEquals(name);
            reader.Read();
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            if (isMember)
            {
                return start..(int)reader.BytesConsumed;
            }
        }

        return null;
    }
}
