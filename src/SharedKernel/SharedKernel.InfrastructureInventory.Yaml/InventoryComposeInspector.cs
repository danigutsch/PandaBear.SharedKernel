using System.Globalization;
using System.Text.Json.Nodes;
using SharpYaml;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks an approved Aspire Compose artifact against its selected inventory host.</summary>
public static class InventoryComposeInspector
{
    /// <summary>Returns the digest-pinned images after checking placement, bind mounts, listeners and credential references.</summary>
    /// <param name="inventory">Validated inventory whose services the artifact must deploy.</param>
    /// <param name="hostId">Selected host.</param>
    /// <param name="yaml">Reviewed native Compose document.</param>
    /// <returns>Service IDs and images, or a redacted diagnostic.</returns>
    /// <exception cref="ArgumentNullException">The inventory or YAML is null.</exception>
    public static Result<IReadOnlyDictionary<string, string>> Images(Inventory inventory, string hostId, string yaml)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(yaml);
        var host = inventory.Hosts.SingleOrDefault(h => h.Id == hostId);
        if (host is null || yaml.Length > 1_048_576)
        {
            return Invalid();
        }

        try
        {
            if (YamlDocumentReader.Read(yaml) is not JsonObject root || !Keys(root, "services", "networks")
                || root["services"] is not JsonObject services || root["networks"] is not JsonObject networks
                || networks.Count != 1 || networks["aspire"] is not JsonObject network || !Keys(network, "driver") || (string?)network["driver"] != "bridge")
            {
                return Invalid();
            }

            var declared = inventory.Services.Where(s => s.Host == hostId).ToArray();
            if (services.Count != declared.Length || services.Count == 0)
            {
                return Invalid();
            }

            Dictionary<string, string> images = new(StringComparer.Ordinal);
            foreach (var service in declared)
            {
                if (services[service.Id] is not JsonObject content
                    || content["image"] is not JsonValue imageValue || !imageValue.TryGetValue<string>(out var image)
                    || image.Split("@sha256:", StringSplitOptions.None) is not [var repository, { Length: 64 } digest] || !digest.All(char.IsAsciiHexDigit)
                    || (string?)content["restart"] != "unless-stopped"
                    || content["networks"] is not JsonArray { Count: 1 } attached || (string?)attached[0] != "aspire"
                    || !Matches(inventory, host, service, content, repository, image))
                {
                    return Invalid();
                }

                images.Add(service.Id, image);
            }

            return Result.Ok<IReadOnlyDictionary<string, string>>(images);
        }
        catch (Exception exception) when (exception is YamlException or FormatException or InvalidOperationException)
        {
            return Invalid();
        }
    }

    private static bool Matches(Inventory inventory, InventoryHost host, InventoryService service, JsonObject content, string repository, string image)
    {
        if (service is RestServerService rest)
        {
            return RestServerComposeInspector.Matches(rest, host, content);
        }

        if (service is VictoriaMetricsService or VictoriaLogsService)
        {
            return TelemetryComposeInspector.Matches(host, service, content, image);
        }

        if (!Keys(content, "image", "restart", "environment", "expose", "volumes", "networks", "healthcheck", "ports", "depends_on")
            || content["environment"] is not JsonObject environment)
        {
            return false;
        }

        if (service is PostgresService database)
        {
            return repository == "docker.io/library/postgres" && content["ports"] is null && environment.Count == 5
                && ProviderHealth.Matches(content, ["CMD", "pg_isready", "-U", "postgres", "-d", database.DatabaseName]) && (string?)environment["POSTGRES_DB"] == database.DatabaseName
                && (string?)environment["POSTGRES_USER"] == "postgres" && (string?)environment["POSTGRES_HOST_AUTH_METHOD"] == "scram-sha-256"
                && (string?)environment["POSTGRES_INITDB_ARGS"] == "--auth-host=scram-sha-256 --auth-local=scram-sha-256"
                && (string?)environment["POSTGRES_PASSWORD"] == "${" + database.ComposePasswordVariable + "}"
                && Mounts(content, (database.StorageRoot, "/var/lib/postgresql"));
        }

        if (service is not ForgejoService forge || inventory.Services.OfType<PostgresService>().SingleOrDefault(db => db.Id == forge.Database && db.Host == host.Id) is not { } db)
        {
            return false;
        }

        var http = Bind(host, forge.HttpNetwork, forge.HttpPort);
        var external = forge.ExternalUrl is null ? "http://" + http + "/" : forge.ExternalUrl.AbsoluteUri.TrimEnd('/') + "/";
        List<string> ports = [http + ":3000"];
        if (forge.Ssh is { } ssh)
        {
            ports.Add(Bind(host, ssh.Network, ssh.Port) + ":2222");
            if ((string?)environment["FORGEJO__server__SSH_LISTEN_PORT"] != "2222" || (string?)environment["FORGEJO__server__SSH_DOMAIN"] != ssh.Host
                || (string?)environment["FORGEJO__server__SSH_PORT"] != ssh.Port.ToString(CultureInfo.InvariantCulture))
            {
                return false;
            }
        }

        return environment.Count == (forge.Ssh is null ? 9 : 12)
            && ProviderHealth.Matches(content, ["CMD", "curl", "-fsS", "-o", "/dev/null", "http://localhost:3000/api/healthz"])
            && (string?)environment["FORGEJO__server__ROOT_URL"] == external
            && (string?)environment["FORGEJO__server__DISABLE_SSH"] == (forge.Ssh is null ? "true" : "false")
            && (string?)environment["FORGEJO__security__INSTALL_LOCK"] == "true" && (string?)environment["FORGEJO__service__DISABLE_REGISTRATION"] == "true"
            && (string?)environment["FORGEJO__database__DB_TYPE"] == "postgres" && (string?)environment["FORGEJO__database__USER"] == "postgres"
            && content["depends_on"] is JsonObject { Count: 1 } dependencies && dependencies[db.Id] is JsonObject dependency && (string?)dependency["condition"] == "service_healthy"
            && repository == "codeberg.org/forgejo/forgejo" && (string?)environment["FORGEJO__database__HOST"] == db.Id + ":5432"
            && (string?)environment["FORGEJO__database__NAME"] == db.DatabaseName && (string?)environment["FORGEJO__database__PASSWD"] == "${" + db.ComposePasswordVariable + "}"
            && content["ports"] is JsonArray published && published.Select(static item => (string?)item).Order(StringComparer.Ordinal).SequenceEqual(ports.Order(StringComparer.Ordinal))
            && Mounts(content, (forge.StorageRoot + "/data", "/var/lib/gitea"), (forge.StorageRoot + "/config", "/etc/gitea"));
    }

    private static bool Mounts(JsonObject service, params ReadOnlySpan<(string Source, string Target)> expected)
    {
        if (service["volumes"] is not JsonArray mounts || mounts.Count != expected.Length)
        {
            return false;
        }

        foreach (var (source, target) in expected)
        {
            if (!mounts.Any(node => node is JsonObject mount && Keys(mount, "type", "source", "target", "read_only")
                && (string?)mount["type"] == "bind" && (string?)mount["source"] == source && (string?)mount["target"] == target && (string?)mount["read_only"] == "false"))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Formats the selected public socket using the declared network interface.</summary>
    internal static string Bind(InventoryHost host, string network, int port)
    {
        var address = host.Addresses.Single(entry => entry.NetworkId == network).Value;
        var listen = address.Contains(':', StringComparison.Ordinal) ? "[" + address + "]" : address;
        return string.Create(CultureInfo.InvariantCulture, $"{listen}:{port}");
    }

    /// <summary>Rejects native fields outside the provider contract.</summary>
    internal static bool Keys(JsonObject value, params string[] keys) => value.All(pair => keys.Contains(pair.Key, StringComparer.Ordinal));

    private static Result<IReadOnlyDictionary<string, string>> Invalid() =>
        Result.Error<IReadOnlyDictionary<string, string>>("The reviewed Compose file must match this host's declared services, credentials, storage, listeners and restart policy.");
}
