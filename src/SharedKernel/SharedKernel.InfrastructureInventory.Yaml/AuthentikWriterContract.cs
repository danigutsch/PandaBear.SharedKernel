using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Describes the complete approved environment and role-specific native wiring for an Authentik writer.</summary>
internal static class AuthentikWriterContract
{
    /// <summary>Builds the native service contract for a server or worker on the selected host.</summary>
    internal static JsonObject Render(AuthentikService service, PostgresService database, InventoryHost host, string role)
    {
        var environment = Environment(service, database);
        var dependencies = new JsonObject { [database.Id] = HealthyDependency() };
        var blueprint = "./" + AuthentikBlueprintFiles.PublishedDirectory(service) + "/blueprints";
        var writer = new JsonObject
        {
            ["image"] = "ghcr.io/goauthentik/server@sha256:" + AuthentikComposeProfile.WriterDigest,
            ["command"] = new JsonArray(role),
            ["environment"] = environment,
            ["depends_on"] = dependencies,
            ["networks"] = new JsonArray("aspire"),
            ["restart"] = "unless-stopped",
            ["stop_grace_period"] = "30s",
            ["healthcheck"] = ComposeResourceContract.Health(["CMD", "ak", "healthcheck"], "15s", "8s", "8", "120s"),
            ["volumes"] = new JsonArray(ComposeResourceContract.Bind(service.StorageRoot + "/data", "/data", false),
                ComposeResourceContract.Bind(service.StorageRoot + "/templates", "/templates", false),
                ComposeResourceContract.Bind(service.StorageRoot + "/certs", "/certs", true),
                ComposeResourceContract.Bind(blueprint, "/blueprints/local", true))
        };
        if (role == "server")
        {
            writer["ports"] = new JsonArray(InventoryComposeInspector.Bind(host, service.Http.Network, service.Http.Port) + ":9000");
            writer["expose"] = new JsonArray("9000");
        }

        if (service.StandbySystemIdentifier is not null)
        {
            var cache = service.Id + "-cache";
            writer["profiles"] = new JsonArray("app");
            environment["AUTHENTIK_REDIS__HOST"] = cache;
            dependencies[cache] = HealthyDependency();
        }

        return writer;
    }

    private static JsonObject Environment(AuthentikService service, PostgresService database)
    {
        var values = new JsonObject
        {
            ["AUTHENTIK_POSTGRESQL__HOST"] = database.Id,
            ["AUTHENTIK_POSTGRESQL__PORT"] = "5432",
            ["AUTHENTIK_POSTGRESQL__NAME"] = database.DatabaseName,
            ["AUTHENTIK_POSTGRESQL__USER"] = "postgres",
            ["AUTHENTIK_POSTGRESQL__PASSWORD"] = "${" + database.ComposePasswordVariable + "}",
            ["AUTHENTIK_WEB__BASE_URL"] = service.ExternalUrl.AbsoluteUri,
            ["AUTHENTIK_DISABLE_STARTUP_ANALYTICS"] = "true",
            ["AUTHENTIK_ERROR_REPORTING__ENABLED"] = "false",
            ["AK_ADMIN_EMAIL"] = service.Identity.AdminEmail.Replace("$", "$$", StringComparison.Ordinal),
            ["AUTHENTIK_SECRET_KEY"] = "${" + service.Identity.SigningKey.ComposeVariable + "}"
        };
        foreach (var binding in service.Identity.Bindings)
        {
            values[binding.Variable] = "${" + binding.Password.ComposeVariable + "}";
        }

        return values;
    }

    private static JsonObject HealthyDependency() => new() { ["condition"] = "service_healthy" };
}
