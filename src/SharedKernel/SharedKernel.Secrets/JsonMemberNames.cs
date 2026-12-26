using System.Globalization;
using System.Text.Json;

namespace SharedKernel.Secrets;

/// <summary>Finds repeated member names in JSON without copying the document, which can be plaintext.</summary>
internal static class JsonMemberNames
{
    private const int MaxLevels = 64;
    private const string NotDistinct = "The decrypted document is not a JSON object with distinct member names.";

    private static readonly string TooDeep = string.Create(
        CultureInfo.InvariantCulture,
        $"The decrypted document nests objects and arrays more than {MaxLevels} levels deep, so its member names are not checked.");

    /// <summary>
    /// Returns why the text is not one JSON object in which no object, at any depth, repeats a member name, or <see langword="null"/>
    /// when it is. The reason never quotes the text. Names are compared ordinally ignoring case, because case-insensitive readers merge
    /// them, and after their escapes are resolved. Only the names become strings; SOPS leaves them in clear, unlike the values. Objects
    /// and arrays may be nested 64 levels deep, the outer object included.
    /// </summary>
    public static string? Problem(ReadOnlySpan<byte> json)
    {
        try
        {
            // WHY: One level more than allowed lets this method see the level that is too deep, instead of an error without a cause.
            var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = MaxLevels + 1 });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return NotDistinct;
            }

            Stack<HashSet<string>> objects = new([NewObject()]);
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject or JsonTokenType.StartArray when reader.CurrentDepth >= MaxLevels:
                        return TooDeep;
                    case JsonTokenType.StartObject:
                        objects.Push(NewObject());
                        break;
                    case JsonTokenType.EndObject:
                        objects.Pop();
                        break;
                    case JsonTokenType.PropertyName when !objects.Peek().Add(reader.GetString()!):
                        return NotDistinct;
                    default:
                        break;
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // WHY: GetString throws InvalidOperationException for a name with an unpaired surrogate or invalid UTF-8.
            return NotDistinct;
        }
    }

    private static HashSet<string> NewObject() => new(StringComparer.OrdinalIgnoreCase);
}
