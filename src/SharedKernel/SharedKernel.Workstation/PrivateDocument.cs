using System.Security.Cryptography;
using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>
/// A decrypted JSON document whose values a <see cref="PrivateFilesStep"/> delivers. No message of this library quotes it. Disposal clears
/// its bytes, which the garbage collector never copies. The runtime can still have copies of single values in memory until the process ends.
/// </summary>
public sealed class PrivateDocument : IDisposable
{
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    private readonly byte[] _bytes;
    private readonly JsonDocument _document;

    private PrivateDocument(byte[] bytes, JsonDocument document)
    {
        _bytes = bytes;
        _document = document;
    }

    /// <summary>Reads a document. The caller clears <paramref name="json"/>.</summary>
    /// <param name="json">The UTF-8 text of a JSON object without a repeated member.</param>
    /// <returns>The document, which the caller disposes.</returns>
    /// <exception cref="InvalidOperationException">The text is not such an object. The message never quotes it.</exception>
    public static PrivateDocument Parse(ReadOnlySpan<byte> json) => Parse(json, "The decrypted document");

    /// <summary>Reads a document that a message calls <paramref name="name"/>.</summary>
    /// <exception cref="InvalidOperationException">The text is not a JSON object without a repeated member. The message never quotes it.</exception>
    internal static PrivateDocument Parse(ReadOnlySpan<byte> json, string name)
    {
        // WHY: The garbage collector does not move a pinned array, so no copy of it stays behind.
        var bytes = GC.AllocateUninitializedArray<byte>(json.Length, pinned: true);
        json.CopyTo(bytes);
        try
        {
            var document = JsonDocument.Parse(bytes, Strict);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return new PrivateDocument(bytes, document);
            }

            document.Dispose();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // WHY: The message of the parser can quote the document. A name with an unpaired surrogate is an InvalidOperationException.
        }

        CryptographicOperations.ZeroMemory(bytes);
        throw new InvalidOperationException($"{name} is not a JSON object with distinct member names.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _document.Dispose();
        CryptographicOperations.ZeroMemory(_bytes);
    }

    /// <summary>Gets the object.</summary>
    internal JsonElement Root => _document.RootElement;

    /// <summary>Returns the value at a path of member names.</summary>
    /// <exception cref="InvalidOperationException">The document has no such value.</exception>
    internal JsonElement Value(string path)
    {
        var current = _document.RootElement;
        foreach (var name in path.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                throw new InvalidOperationException($"The decrypted document has no member {path}.");
            }
        }

        return current.ValueKind == JsonValueKind.Null ? throw new InvalidOperationException($"The member {path} of the decrypted document is null.") : current;
    }
}
