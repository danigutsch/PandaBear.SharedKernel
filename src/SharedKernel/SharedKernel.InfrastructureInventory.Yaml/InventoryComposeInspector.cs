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
    /// <returns>Every native service name and image, including generated application roles, or a redacted diagnostic.</returns>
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
            var declared = inventory.Services.Where(s => s.Host == hostId).ToArray();
            if (YamlDocumentReader.Read(yaml) is not JsonObject root || !Keys(root, "services", "networks")
                || root["services"] is not JsonObject services || root["networks"] is not JsonObject networks
                || !ComposeNetworks.MatchProject(networks, declared))
            {
                return Invalid();
            }

            Dictionary<string, string> images = new(StringComparer.Ordinal);
            var applications = declared.OfType<AuthentikService>().ToArray();
            if (!AuthentikComposeInspector.Add(applications, declared, host, services, images))
            {
                return Invalid();
            }

            var databases = applications.Select(app => app.Database).ToHashSet(StringComparer.Ordinal);
            foreach (var service in declared.Where(service => service is not AuthentikService && !(service is PostgresService && databases.Contains(service.Id))))
            {
                if (services[service.Id] is not JsonObject content || ApprovedImage(inventory, host, service, content) is not { } image
                    || !images.TryAdd(service.Id, image))
                {
                    return Invalid();
                }
            }

            return images.Count > 0 && images.Count == services.Count ? Result.Ok<IReadOnlyDictionary<string, string>>(images) : Invalid();
        }
        catch (Exception exception) when (exception is YamlException or FormatException or InvalidOperationException)
        {
            return Invalid();
        }
    }

    private static string? ApprovedImage(Inventory inventory, InventoryHost host, InventoryService service, JsonObject content)
    {
        if (content["image"] is not JsonValue imageValue || !imageValue.TryGetValue<string>(out var image)
            || image.Split("@sha256:", StringSplitOptions.None) is not [var repository, { Length: 64 } digest] || !digest.All(char.IsAsciiHexDigit)
            || (string?)content["restart"] != "unless-stopped" || !ComposeNetworks.MatchService(content["networks"], service))
        {
            return null;
        }

        var matches = service switch
        {
            RestServerService rest => RestServerComposeInspector.Matches(rest, host, content),
            SyncthingService sync => SyncthingComposeInspector.Matches(sync, host, content),
            VictoriaMetricsService or VictoriaLogsService => TelemetryComposeInspector.Matches(host, service, content, image),
            _ => ForgejoComposeContract.Matches(inventory, host, service, content, repository)
        };
        return matches ? image : null;
    }

    /// <summary>Requires precisely the writable data binds supplied by the provider.</summary>
    internal static bool Mounts(JsonObject service, params ReadOnlySpan<(string Source, string Target)> expected)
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
