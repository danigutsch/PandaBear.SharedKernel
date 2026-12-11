using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the server, worker and site-defined identity inputs of an Authentik instance.</summary>
internal static class AuthentikSchema
{
    /// <summary>Reads the native installation and OIDC verification declarations.</summary>
    /// <exception cref="FormatException">A field has an invalid shape.</exception>
    internal static AuthentikService Read(JsonObject node)
    {
        var standby = node.Remove("standby", out var mode) ? Text(Fields(mode, "standby", "systemIdentifier")["systemIdentifier"], "systemIdentifier") : null;
        Fields(node, "Authentik service", "id", "host", "type", "storageRoot", "database", "httpNetwork", "httpPort", "externalUrl", "adminEmail", "adminUsername", "signingKey", "bindings", "blueprints", "applications");
        string Field(string name) => Text(node[name], name);
        var signing = Fields(node["signingKey"], "signing key", "parameter", "secret");
        var identity = new AuthentikConfiguration(Field("adminEmail"), Field("adminUsername"), Password(signing), Sequence(node, "bindings", Binding),
            Sequence(node, "blueprints", Blueprint), Sequence(node, "applications", Application));
        return new AuthentikService(Field("id"), Field("host"), Field("storageRoot"), Field("database"), new ServiceHttpEndpoint(Field("httpNetwork"), Integer(node, "httpPort")),
            Absolute(node, "externalUrl"), identity)
        { StandbySystemIdentifier = standby };
    }

    private static AuthentikBinding Binding(JsonNode? node)
    {
        var binding = Fields(node, "blueprint binding", "variable", "parameter", "secret");
        return new AuthentikBinding(Text(binding["variable"], "variable"), Password(binding));
    }

    private static AuthentikBlueprint Blueprint(JsonNode? node)
    {
        var file = Fields(node, "blueprint", "path", "sha256");
        return new AuthentikBlueprint(Text(file["path"], "path"), Text(file["sha256"], "sha256"));
    }

    private static AuthentikApplication Application(JsonNode? node)
    {
        var app = Fields(node, "OIDC application", "slug", "clientId", "redirectUri");
        return new AuthentikApplication(Text(app["slug"], "slug"), Text(app["clientId"], "clientId"), Absolute(app, "redirectUri"));
    }

    private static ServicePassword Password(JsonObject node) => new(Text(node["parameter"], "parameter"), Text(node["secret"], "secret"));

    private static Uri Absolute(JsonObject node, string key) => Uri.TryCreate(Text(node[key], key), UriKind.Absolute, out var url)
        ? url : throw new FormatException("Expected an absolute URI.");
}
