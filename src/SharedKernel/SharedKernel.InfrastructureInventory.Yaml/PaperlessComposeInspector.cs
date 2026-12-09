using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Approves a Paperless archive and the dedicated PostgreSQL and Redis services in its reviewed artifact.</summary>
internal static class PaperlessComposeInspector
{
    private const string DatabaseImage = "docker.io/library/postgres@sha256:ff87138949ad9a46f32ff23bd6852b52ce024a13dffe9b4087be98292cdd3b4f";
    private const string BrokerImage = "docker.io/library/redis@sha256:1f88291b4c57bdf249f02eb085a8669889b2d2954e91d4de5118a5da6b78dd53";

    /// <summary>Checks all three pinned native roles of each declared document archive.</summary>
    internal static bool Add(IEnumerable<PaperlessService> archives, InventoryHost host, JsonObject native, Dictionary<string, string> images)
    {
        foreach (var service in archives)
        {
            var database = Dependency(DatabaseImage, "5432", service.StorageRoot + "/postgres", "/var/lib/postgresql/data",
                ["CMD", "pg_isready", "-U", "paperless", "-d", "paperless"]);
            database["environment"] = new JsonObject
            {
                ["POSTGRES_HOST_AUTH_METHOD"] = "scram-sha-256",
                ["POSTGRES_INITDB_ARGS"] = "--auth-host=scram-sha-256 --auth-local=scram-sha-256",
                ["POSTGRES_USER"] = "paperless",
                ["POSTGRES_PASSWORD"] = "${" + service.Settings.DatabasePassword.ComposeVariable + "}",
                ["POSTGRES_DB"] = "paperless"
            };
            var broker = Dependency(BrokerImage, "6379", service.StorageRoot + "/redis", "/data", ["CMD", "redis-cli", "ping"]);
            if (!ComposeResourceContract.Add(service.Id + "-db", database, native, images)
                || !ComposeResourceContract.Add(service.Id + "-broker", broker, native, images)
                || !ComposeResourceContract.Add(service.Id, PaperlessWebContract.Render(service, host), native, images))
            {
                return false;
            }
        }

        return true;
    }

    private static JsonObject Dependency(string image, string port, string source, string target, string[] probe) => new()
    {
        ["image"] = image,
        ["expose"] = new JsonArray(port),
        ["volumes"] = new JsonArray(ComposeResourceContract.Bind(source, target, false)),
        ["networks"] = new JsonArray("aspire"),
        ["restart"] = "unless-stopped",
        ["healthcheck"] = ComposeResourceContract.Health(probe, "10s", "5s", "10", "15s")
    };
}
