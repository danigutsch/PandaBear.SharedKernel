using System.Text.Json;
using System.Text.Unicode;
using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Checks that the content of a restored file has the syntax of its format, which a truncated or overwritten file does not, and that it has the
/// declared member.
/// </summary>
internal static class RestoredContent
{
    private const string Json = "json";
    private const string JsonWithComments = "jsonc";
    private const string Yaml = "yaml";
    private const int MaxJsonDepth = 64;
    private const int MaxXmlDepth = 256;

    /// <summary>The format whose members are elements and attributes.</summary>
    public const string Xml = "xml";

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>Reports whether a value is a format.</summary>
    public static bool IsFormat(string format) => format is Json or JsonWithComments or Xml or Yaml;

    /// <summary>
    /// Returns what is wrong with the content, or <see langword="null"/> when it is as declared. JSON must be UTF-8; XML must have no document type
    /// definition. The text never quotes the content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="proof">The declaration, which has a format.</param>
    public static string? Problem(byte[] content, RestoreProofDeclaration proof)
    {
        var format = proof.Content!;
        try
        {
            return format switch
            {
                Yaml => RestoredYaml.Problem(content, proof),
                Xml => XmlProblem(content, proof),
                _ => JsonProblem(content, proof),
            };
        }
        catch (Exception exception) when (exception is JsonException or XmlException or InvalidOperationException)
        {
            // WHY: A name or a text of JSON can hold an escape that is no Unicode, which only reading it shows.
            return Invalid(format);
        }
    }

    private static string Invalid(string format) => $"The restored file is not valid {format}.";

    private static string? JsonProblem(byte[] content, RestoreProofDeclaration proof)
    {
        var json = content.AsMemory();
        json = json.Span.StartsWith(Utf8ByteOrderMark) ? json[Utf8ByteOrderMark.Length..] : json;
        var allowsComments = proof.Content == JsonWithComments;
        var comments = allowsComments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow;
        if (!Utf8.IsValid(json.Span)
            || !IsJson(json.Span, new JsonReaderOptions { MaxDepth = MaxJsonDepth, AllowTrailingCommas = allowsComments, CommentHandling = comments }))
        {
            return Invalid(proof.Content!);
        }

        if (proof.Member is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(
            json, new JsonDocumentOptions { MaxDepth = MaxJsonDepth, AllowTrailingCommas = allowsComments, CommentHandling = comments });
        return RestoredMember.Problem(document.RootElement, proof, RestoredJson.Children, RestoredJson.Value);
    }

    private static bool IsJson(ReadOnlySpan<byte> content, JsonReaderOptions options)
    {
        Utf8JsonReader reader = new(content, options);
        var hasValue = false;
        while (reader.Read())
        {
            hasValue = true;
        }

        return hasValue;
    }

    private static string? XmlProblem(byte[] content, RestoreProofDeclaration proof)
    {
        if (!IsXml(content))
        {
            return Invalid(Xml);
        }

        if (proof.Member is null)
        {
            return null;
        }

        using var reader = OpenXml(content);
        return RestoredMember.Problem<XObject>(XDocument.Load(reader), proof, RestoredXml.Children, RestoredXml.Value);
    }

    private static XmlReader OpenXml(byte[] content) => XmlReader.Create(
        new MemoryStream(content),
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = content.Length, CloseInput = true });

    private static bool IsXml(byte[] content)
    {
        using var reader = OpenXml(content);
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
