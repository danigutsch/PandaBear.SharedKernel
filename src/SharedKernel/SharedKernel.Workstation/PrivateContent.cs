using System.Buffers;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>Makes the content of a private file from the values of a document. No message has a value.</summary>
/// <param name="document">The document.</param>
/// <param name="home">The home directory, for the signing keys.</param>
internal sealed class PrivateContent(PrivateDocument document, string home)
{
    /// <summary>Returns the content of a target.</summary>
    /// <param name="files">The declared files of the target. Several ones are members of the same JSON object.</param>
    /// <param name="installed">The installed content, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">The document has no usable value, or the installed content is not a JSON object.</exception>
    public ReadOnlyMemory<byte> Render(IReadOnlyList<PrivateFile> files, ReadOnlyMemory<byte>? installed) => files[0].Format switch
    {
        PrivateFile.JsonMember => JsonMembers.Merge(installed, Members(files)),
        PrivateFile.GitIdentity => Identity(files[0]),
        _ => TemplateText.Utf8.GetBytes(Text(document.Value(files[0].Member), files[0].Member)),
    };

    /// <summary>Returns the targets whose content has the signing key that the host chose, and not one of the document.</summary>
    /// <param name="files">The declared files, which can be rendered.</param>
    public IEnumerable<string> Keyed(IReadOnlyList<PrivateFile> files) => files
        .Where(file => file.Format == PrivateFile.GitIdentity && !HasSigningKey(document.Value(file.Member)))
        .Select(static file => file.Target);

    private static bool HasSigningKey(JsonElement identity) => identity.TryGetProperty("signingKey", out _);

    private static string Text(JsonElement value, string path) => value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
        ? text
        : throw new InvalidOperationException($"The member {path} of the decrypted document must be a text that is not empty.");

    private ReadOnlyMemory<byte> Members(IReadOnlyList<PrivateFile> files)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            foreach (var file in files)
            {
                writer.WritePropertyName(file.Name!);
                document.Value(file.Member).WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }

    private byte[] Identity(PrivateFile file)
    {
        var identity = document.Value(file.Member);
        if (identity.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"The member {file.Member} of the decrypted document must be an object with name and email.");
        }

        StringBuilder content = new("[user]\n");
        content.Append("\tname = ").Append(Quoted("name")).Append('\n');
        content.Append("\temail = ").Append(Quoted("email")).Append('\n');
        if (HasSigningKey(identity))
        {
            content.Append("\tsigningkey = ").Append(Quoted("signingKey")).Append('\n');
        }
        else if (GitDeclaration.SigningKey(file.SigningKeys, home) is { } key)
        {
            content.Append("\tsigningkey = ").Append(key).Append('\n');
        }

        return TemplateText.Utf8.GetBytes(content.ToString());

        string Quoted(string name)
        {
            var path = $"{file.Member}.{name}";
            var text = Text(document.Value(path), path);

            // WHY: A line break would start another setting of Git, such as a command that it runs.
            return string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl)
                ? throw new InvalidOperationException($"The member {path} of the decrypted document must be visible text on one line.")
                : $"\"{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
        }
    }
}
