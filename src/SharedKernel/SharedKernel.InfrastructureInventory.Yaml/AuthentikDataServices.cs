using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Defines the reviewed PostgreSQL and standby cache service mappings for Authentik.</summary>
internal static class AuthentikDataServices
{
    /// <summary>Requires a pinned PostgreSQL 18 database and the exact native guard for an existing standby.</summary>
    internal static JsonObject Database(PostgresService database, string? systemIdentifier)
    {
        var node = new JsonObject
        {
            ["image"] = "docker.io/library/postgres@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42",
            ["environment"] = new JsonObject
            {
                ["POSTGRES_HOST_AUTH_METHOD"] = "scram-sha-256",
                ["POSTGRES_INITDB_ARGS"] = "--auth-host=scram-sha-256 --auth-local=scram-sha-256",
                ["POSTGRES_USER"] = "postgres",
                ["POSTGRES_PASSWORD"] = "${" + database.ComposePasswordVariable + "}",
                ["POSTGRES_DB"] = database.DatabaseName
            },
            ["expose"] = new JsonArray("5432"),
            ["volumes"] = new JsonArray(Bind(database.StorageRoot, "/var/lib/postgresql", false)),
            ["networks"] = new JsonArray("aspire"),
            ["restart"] = "unless-stopped",
            ["healthcheck"] = Health(["CMD", "pg_isready", "-U", "postgres", "-d", database.DatabaseName], "10s", "5s", "10", "20s")
        };
        if (systemIdentifier is not null)
        {
            node["entrypoint"] = new JsonArray("/bin/sh");
            node["stop_grace_period"] = "120s";
            node["command"] = Sequence(AuthentikComposeProfile.StandbyArguments(systemIdentifier));
        }

        return node;
    }

    /// <summary>Requires a private pinned Valkey service gated by the application profile.</summary>
    internal static JsonObject Cache(AuthentikService service) => new()
    {
        ["image"] = "docker.io/valkey/valkey@sha256:" + AuthentikComposeProfile.CacheDigest,
        ["command"] = new JsonArray("--save", "60", "1", "--loglevel", "warning"),
        ["expose"] = new JsonArray("6379"),
        ["volumes"] = new JsonArray(Bind(service.StorageRoot + "/redis", "/data", false)),
        ["networks"] = new JsonArray("aspire"),
        ["restart"] = "unless-stopped",
        ["healthcheck"] = Health(["CMD-SHELL", "valkey-cli ping | grep -Fxq PONG"], "10s", "5s", "5", "0s"),
        ["profiles"] = new JsonArray("app"),
        ["stop_grace_period"] = "30s"
    };

    /// <summary>Builds the bind mapping with explicit read-only mode.</summary>
    internal static JsonObject Bind(string source, string target, bool readOnly) => new()
    {
        ["type"] = "bind",
        ["source"] = source,
        ["target"] = target,
        ["read_only"] = readOnly ? "true" : "false"
    };

    /// <summary>Builds the native readiness contract, including all timings.</summary>
    internal static JsonObject Health(string[] command, string interval, string timeout, string retries, string start) => new()
    {
        ["test"] = Sequence(command),
        ["interval"] = interval,
        ["timeout"] = timeout,
        ["retries"] = retries,
        ["start_period"] = start
    };

    private static JsonArray Sequence(string[] values) => new(values.Select(value => (JsonNode?)value).ToArray());
}
