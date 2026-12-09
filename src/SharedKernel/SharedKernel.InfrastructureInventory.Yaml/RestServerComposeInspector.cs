using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks the native rest-server process, authentication bindings, listener and persistent repository root before deployment.</summary>
public static class RestServerComposeInspector
{
    /// <summary>Checks one service mapping as read from the reviewed native Compose document.</summary>
    /// <param name="service">Validated rest-server declaration.</param>
    /// <param name="host">Selected site host.</param>
    /// <param name="native">Native service mapping, whose scalar values are read as YAML text.</param>
    /// <returns>Whether the artifact implements exactly the declared backup target.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static bool Matches(RestServerService service, InventoryHost host, JsonObject native)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(native);
        try
        {
            if (service.Host != host.Id || native.Any(field => field.Key is not ("image" or "entrypoint" or "command" or "environment" or "networks" or "ports" or "expose" or "volumes" or "healthcheck" or "restart" or "stop_grace_period"))
                || (string?)native["image"] != RestServerComposeProfile.Image || (string?)native["restart"] != "unless-stopped" || (string?)native["stop_grace_period"] != "10s"
                || !Sequence(native["entrypoint"], ["/bin/sh"]) || !Sequence(native["command"], RestServerComposeProfile.Arguments(service, compose: true))
                || !Sequence(native["networks"], ["aspire"]) || !Sequence(native["expose"], ["8000"])
                || !HealthMatches(native["healthcheck"]) || !StorageMatches(native["volumes"], service.StorageRoot)
                || native["environment"] is not JsonObject environment || environment.Count != service.Accounts.Count)
            {
                return false;
            }

            var index = 0;
            foreach (var account in service.Accounts.OrderBy(account => account.Username, StringComparer.Ordinal))
            {
                if ((string?)environment[RestServerComposeProfile.EnvironmentName(index++)] != "${" + account.Hash.ComposeVariable + "}")
                {
                    return false;
                }
            }

            if (service.Http is not { } http)
            {
                return native["ports"] is null or JsonArray { Count: 0 };
            }

            var address = host.Addresses.Single(entry => entry.NetworkId == http.Network).Value;
            var listen = address.Contains(':', StringComparison.Ordinal) ? "[" + address + "]" : address;
            return Sequence(native["ports"], [string.Create(CultureInfo.InvariantCulture, $"{listen}:{http.Port}:8000")]);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool HealthMatches(JsonNode? node) => node is JsonObject { Count: 5 } health
        && Sequence(health["test"], ["CMD-SHELL", RestServerComposeProfile.Challenge]) && (string?)health["interval"] == "15s"
        && (string?)health["timeout"] == "5s" && (string?)health["retries"] == "4" && (string?)health["start_period"] == "0s";

    private static bool StorageMatches(JsonNode? node, string root) => node is JsonArray { Count: 1 } volumes && volumes[0] is JsonObject { Count: 4 } volume
        && (string?)volume["type"] == "bind" && (string?)volume["source"] == root && (string?)volume["target"] == "/data" && (string?)volume["read_only"] == "false";

    private static bool Sequence(JsonNode? value, string[] expected) => value is JsonArray array
        && array.Select(static entry => (string?)entry).SequenceEqual(expected, StringComparer.Ordinal);
}
