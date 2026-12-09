using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the machine-readable interface: the domain, the resolvers and every endpoint with its URL and gate read from the portal catalog.</summary>
internal static class InterfaceRenderer
{
    /// <summary>Renders the JSON document.</summary>
    /// <param name="declaration">The declared provenance text.</param>
    /// <param name="catalog">The validated endpoints and resolvers.</param>
    /// <param name="portal">The portal catalog that decides each URL and gate.</param>
    /// <param name="domain">The public domain.</param>
    /// <returns>The JSON text with line feeds and a final line feed.</returns>
    /// <exception cref="FormatException">An endpoint names a host that the portal catalog does not publish.</exception>
    internal static string Render(InterfaceDeclaration declaration, InterfaceCatalog catalog, PortalCatalog portal, string domain)
    {
        var gates = portal.Entries.ToDictionary(static entry => entry.Host, static entry => entry.Auth, StringComparer.Ordinal);
        var missing = catalog.Endpoints.FirstOrDefault(endpoint => !gates.ContainsKey(endpoint.Host));
        if (missing is not null)
        {
            throw new FormatException($"{missing.Name}: host '{missing.Host}' is in no portal-catalog entry, so it has neither a URL nor a declared gate.");
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("generated_by", declaration.GeneratedBy);
            writer.WriteString("source", declaration.Source);
            writer.WriteString("domain", domain);
            writer.WriteStartArray("resolvers");
            catalog.Resolvers.ToList().ForEach(writer.WriteStringValue);
            writer.WriteEndArray();
            writer.WriteStartArray("endpoints");
            foreach (var endpoint in catalog.Endpoints)
            {
                Endpoint(writer, endpoint, domain, gates[endpoint.Host]);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()) + "\n";
    }

    private static void Endpoint(Utf8JsonWriter writer, InterfaceEndpoint endpoint, string domain, string gate)
    {
        writer.WriteStartObject();
        writer.WriteString("name", endpoint.Name);
        writer.WriteString("url", $"https://{endpoint.Host}.{domain}{endpoint.Path}");
        writer.WriteString("protocol", endpoint.Protocol);
        writer.WriteString("auth", gate);
        if (endpoint.Credential is { } credential)
        {
            writer.WriteStartObject("credential");
            credential.ToList().ForEach(pair => writer.WriteString(pair.Key, pair.Value));
            writer.WriteEndObject();
        }

        if (endpoint.Note is { } note)
        {
            writer.WriteString("note", note);
        }

        writer.WriteEndObject();
    }
}
