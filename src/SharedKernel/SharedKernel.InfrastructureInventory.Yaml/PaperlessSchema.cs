using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the document stack and independent operator custody from a site declaration.</summary>
internal static class PaperlessSchema
{
    /// <summary>Reads the validated version-one Paperless fields.</summary>
    /// <exception cref="FormatException">A required field is missing or malformed.</exception>
    internal static PaperlessService Read(JsonObject node)
    {
        var oidc = node.Remove("oidcProviders", out var providers) ? Password(providers, "oidcProviders") : null;
        Fields(node, "Paperless service", "id", "type", "host", "storageRoot", "libraryRoot", "libraryMarkerSha256", "httpNetwork", "httpPort", "externalUrl", "owner",
            "signingKey", "databasePassword", "ocrLanguages", "consumer", "readback", "exportPassphraseSecret");
        string Field(string name) => Text(node[name], name);
        var owner = Fields(node["owner"], "owner", "username", "email", "password");
        var account = new PaperlessOwner(Text(owner["username"], "username"), Text(owner["email"], "email"), Password(owner["password"], "password"));
        var readNode = node["readback"] as JsonObject;
        var reader = readNode is not null && readNode.Remove("user", out var user) ? Text(user, "user") : null;
        var read = Fields(readNode, "readback", "tokenSecret", "documentId", "originalBytes", "originalSha256");
        var receipt = new PaperlessReceipt(Text(read["tokenSecret"], "tokenSecret"), Integer(read, "documentId"), Integer(read, "originalBytes"), Text(read["originalSha256"], "originalSha256"))
        {
            Username = reader
        };
        var worker = Fields(node["consumer"], "consumer", "pollingSeconds", "stabilitySeconds", "workers", "threadsPerWorker");
        var consumer = new PaperlessConsumer(Integer(worker, "pollingSeconds"), Integer(worker, "stabilitySeconds"), Integer(worker, "workers"), Integer(worker, "threadsPerWorker"));
        var settings = new PaperlessSettings(account, Password(node["signingKey"], "signingKey"), Password(node["databasePassword"], "databasePassword"), oidc,
            Sequence(node, "ocrLanguages", lang => Text(lang, "OCR language")), consumer);
        var library = new PaperlessLibrary(Field("libraryRoot"), Field("libraryMarkerSha256"), Field("exportPassphraseSecret"), receipt);
        var origin = Uri.TryCreate(Field("externalUrl"), UriKind.Absolute, out var url) ? url : throw new FormatException("The archive requires an absolute externalUrl.");
        return new PaperlessService(Field("id"), Field("host"), Field("storageRoot"), library, new ServiceHttpEndpoint(Field("httpNetwork"), Integer(node, "httpPort")), origin, settings);
    }

    private static ServicePassword Password(JsonNode? node, string field)
    {
        var binding = Fields(node, field, "parameter", "secret");
        return new ServicePassword(Text(binding["parameter"], "parameter"), Text(binding["secret"], "secret"));
    }
}
