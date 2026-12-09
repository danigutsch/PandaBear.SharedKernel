using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks the database and application contracts for a selected Forgejo site.</summary>
internal static class ForgejoComposeContract
{
    /// <summary>Checks the native fields and credentials for one reviewed Forgejo or PostgreSQL service.</summary>
    internal static bool Matches(Inventory inventory, InventoryHost host, InventoryService service, JsonObject content, string repository)
    {
        if (!InventoryComposeInspector.Keys(content, "image", "restart", "environment", "expose", "volumes", "networks", "healthcheck", "ports", "depends_on")
            || content["environment"] is not JsonObject environment)
        {
            return false;
        }

        if (service is PostgresService database)
        {
            return repository == "docker.io/library/postgres" && content["ports"] is null && DatabaseEnvironment(environment, database)
                && ProviderHealth.Matches(content, ["CMD", "pg_isready", "-U", "postgres", "-d", database.DatabaseName])
                && InventoryComposeInspector.Mounts(content, (database.StorageRoot, "/var/lib/postgresql"));
        }

        if (service is not ForgejoService forge || repository != "codeberg.org/forgejo/forgejo"
            || inventory.Services.OfType<PostgresService>().SingleOrDefault(db => db.Id == forge.Database && db.Host == host.Id) is not { } db)
        {
            return false;
        }

        return ForgeEnvironment(environment, db, forge, host) && PublishedPorts(content, environment, forge, host)
            && content["depends_on"] is JsonObject { Count: 1 } dependencies && dependencies[db.Id] is JsonObject dependency && (string?)dependency["condition"] == "service_healthy"
            && ProviderHealth.Matches(content, ["CMD", "curl", "-fsS", "-o", "/dev/null", "http://localhost:3000/api/healthz"])
            && InventoryComposeInspector.Mounts(content, (forge.StorageRoot + "/data", "/var/lib/gitea"), (forge.StorageRoot + "/config", "/etc/gitea"));
    }

    private static bool DatabaseEnvironment(JsonObject environment, PostgresService db) =>
        environment.Count == 5 && (string?)environment["POSTGRES_DB"] == db.DatabaseName && (string?)environment["POSTGRES_USER"] == "postgres"
        && (string?)environment["POSTGRES_HOST_AUTH_METHOD"] == "scram-sha-256"
        && (string?)environment["POSTGRES_INITDB_ARGS"] == "--auth-host=scram-sha-256 --auth-local=scram-sha-256"
        && (string?)environment["POSTGRES_PASSWORD"] == "${" + db.ComposePasswordVariable + "}";

    private static bool ForgeEnvironment(JsonObject environment, PostgresService db, ForgejoService forge, InventoryHost host)
    {
        var address = InventoryComposeInspector.Bind(host, forge.HttpNetwork, forge.HttpPort);
        var external = forge.ExternalUrl is null ? "http://" + address + "/" : forge.ExternalUrl.AbsoluteUri.TrimEnd('/') + "/";
        return environment.Count == (forge.Ssh is null ? 9 : 12) && (string?)environment["FORGEJO__server__ROOT_URL"] == external
            && (string?)environment["FORGEJO__server__DISABLE_SSH"] == (forge.Ssh is null ? "true" : "false")
            && (string?)environment["FORGEJO__security__INSTALL_LOCK"] == "true" && (string?)environment["FORGEJO__service__DISABLE_REGISTRATION"] == "true"
            && (string?)environment["FORGEJO__database__DB_TYPE"] == "postgres" && (string?)environment["FORGEJO__database__USER"] == "postgres"
            && (string?)environment["FORGEJO__database__HOST"] == db.Id + ":5432" && (string?)environment["FORGEJO__database__NAME"] == db.DatabaseName
            && (string?)environment["FORGEJO__database__PASSWD"] == "${" + db.ComposePasswordVariable + "}";
    }

    private static bool PublishedPorts(JsonObject content, JsonObject environment, ForgejoService forge, InventoryHost host)
    {
        List<string> expected = [InventoryComposeInspector.Bind(host, forge.HttpNetwork, forge.HttpPort) + ":3000"];
        if (forge.Ssh is { } ssh)
        {
            expected.Add(InventoryComposeInspector.Bind(host, ssh.Network, ssh.Port) + ":2222");
            if ((string?)environment["FORGEJO__server__SSH_LISTEN_PORT"] != "2222" || (string?)environment["FORGEJO__server__SSH_DOMAIN"] != ssh.Host
                || (string?)environment["FORGEJO__server__SSH_PORT"] != ssh.Port.ToString(CultureInfo.InvariantCulture))
            {
                return false;
            }
        }

        return content["ports"] is JsonArray published
            && published.Select(static item => (string?)item).Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal));
    }
}
