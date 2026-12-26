using System.Text.Json;

namespace SharedKernel.Secrets;

/// <summary>Finds repeated member names in JSON without copying the document, which can be plaintext.</summary>
internal static class JsonMemberNames
{
    /// <summary>
    /// Returns whether the text is one JSON object in which no object, at any depth, repeats a member name. Names are compared
    /// without regard to case, because case-insensitive readers merge them, and after their escapes are resolved. Only the names become strings; SOPS leaves them in clear, unlike the values.
    /// </summary>
    public static bool AreDistinct(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            Stack<HashSet<string>> objects = new([NewObject()]);
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        objects.Push(NewObject());
                        break;
                    case JsonTokenType.EndObject:
                        objects.Pop();
                        break;
                    case JsonTokenType.PropertyName when !objects.Peek().Add(reader.GetString()!):
                        return false;
                    default:
                        break;
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // WHY: GetString throws InvalidOperationException for a name with an unpaired surrogate or invalid UTF-8.
            return false;
        }
    }

    private static HashSet<string> NewObject() => new(StringComparer.OrdinalIgnoreCase);
}
