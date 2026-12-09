using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the bookmark-sync account import of one person. The password and the passphrase are written as explicit empty strings, because a missing password key resolves to the importer's placeholder.</summary>
internal static class BookmarkProfileRenderer
{
    /// <summary>Renders the JSON array with one account.</summary>
    /// <param name="declaration">The declared target.</param>
    /// <param name="person">The person; the account is built for nobody else.</param>
    /// <param name="domain">The public domain.</param>
    /// <returns>The JSON text with line feeds and a final line feed.</returns>
    internal static string Render(BookmarkProfileDeclaration declaration, AuthentikPerson person, string domain)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartArray();
            writer.WriteStartObject();
            writer.WriteString("type", "webdav");
            writer.WriteString("url", $"https://{declaration.HostLabel}.{domain}/{declaration.WebDavPath}");
            writer.WriteString("username", person.Username);
            writer.WriteString("password", string.Empty);
            writer.WriteString("bookmark_file", declaration.BookmarkFile);
            writer.WriteString("bookmark_file_type", "xbel");
            writer.WriteBoolean("includeCredentials", false);
            writer.WriteBoolean("allowRedirects", false);
            writer.WriteString("passphrase", string.Empty);
            writer.WriteString("label", $"{declaration.Label} ({domain})");
            writer.WriteEndObject();
            writer.WriteEndArray();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()) + "\n";
    }
}
