using System.Text.Json;
using System.Text.Unicode;
using System.Xml;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks that the content of a restored file has the syntax of its format, which a truncated or overwritten file does not.</summary>
internal static class RestoredContent
{
    private const string Json = "json";
    private const string JsonWithComments = "jsonc";
    private const string Xml = "xml";
    private const int MaxJsonDepth = 64;
    private const int MaxXmlDepth = 256;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>Reports whether a value is a format.</summary>
    public static bool IsFormat(string format) => format is Json or JsonWithComments or Xml;

    /// <summary>Reports whether the content has the syntax of a format. JSON must be UTF-8; XML must have no document type definition.</summary>
    public static bool IsValid(byte[] content, string format)
    {
        try
        {
            if (format == Xml)
            {
                return IsXml(content);
            }

            var json = content.AsSpan();
            json = json.StartsWith(Utf8ByteOrderMark) ? json[Utf8ByteOrderMark.Length..] : json;
            return Utf8.IsValid(json) && IsJson(json, format == JsonWithComments);
        }
        catch (Exception exception) when (exception is JsonException or XmlException)
        {
            return false;
        }
    }

    private static bool IsJson(ReadOnlySpan<byte> content, bool allowsComments)
    {
        Utf8JsonReader reader = new(content, new JsonReaderOptions
        {
            MaxDepth = MaxJsonDepth,
            AllowTrailingCommas = allowsComments,
            CommentHandling = allowsComments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow,
        });
        var hasValue = false;
        while (reader.Read())
        {
            hasValue = true;
        }

        return hasValue;
    }

    private static bool IsXml(byte[] content)
    {
        using MemoryStream stream = new(content);
        using var reader = XmlReader.Create(
            stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = content.Length });
        while (reader.Read())
        {
            if (reader is { NodeType: XmlNodeType.Element, Depth: >= MaxXmlDepth })
            {
                return false;
            }
        }

        return true;
    }
}
