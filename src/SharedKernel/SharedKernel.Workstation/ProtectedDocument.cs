using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.Workstation;

/// <summary>Reads JSON whose content must not appear in a message, because it comes from protected data.</summary>
internal static class ProtectedDocument
{
    /// <summary>Reads a document of version 1.</summary>
    /// <param name="json">The UTF-8 document.</param>
    /// <param name="name">What the document holds, for the message.</param>
    /// <param name="typeInfo">The shape of the document.</param>
    /// <param name="version">Returns the version of the document.</param>
    /// <exception cref="InvalidOperationException">The document is not valid. The message names at most a line.</exception>
    public static T Parse<T>(ReadOnlySpan<byte> json, string name, JsonTypeInfo<T> typeInfo, Func<T, int> version)
        where T : class
    {
        T? document;
        try
        {
            document = JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (JsonException exception)
        {
            // WHY: The message and the path of the serializer quote names and values of the document.
            var line = exception.LineNumber is { } index ? string.Create(CultureInfo.InvariantCulture, $" See line {index + 1}.") : string.Empty;
            throw new InvalidOperationException($"The document of {name} is not valid JSON of its format.{line}");
        }

        return document is not null && version(document) == 1
            ? document
            : throw new InvalidOperationException($"The document of {name} must be an object whose version is 1.");
    }
}
