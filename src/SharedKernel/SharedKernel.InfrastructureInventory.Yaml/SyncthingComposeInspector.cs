using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks reviewed native Syncthing service mappings before an operator applies them.</summary>
public static class SyncthingComposeInspector
{
    /// <summary>Requires the pinned process, private control plane, exact peer configuration, credential bindings and persistent mount.</summary>
    /// <param name="service">Validated site declaration.</param>
    /// <param name="host">Selected site host.</param>
    /// <param name="native">Service mapping with YAML scalar values represented as strings.</param>
    /// <returns>Whether the complete mapping matches the declared node.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static bool Matches(SyncthingService service, InventoryHost host, JsonObject native)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(native);
        var addresses = host.Addresses.Where(item => item.NetworkId == service.SyncNetwork).ToArray();
        if (service.Host != host.Id || addresses.Length != 1)
        {
            return false;
        }

        var address = addresses[0].Value;
        var listen = address.Contains(':', StringComparison.Ordinal) ? "[" + address + "]" : address;
        var expected = new JsonObject
        {
            ["image"] = SyncthingComposeProfile.Image,
            ["user"] = "1000:1000",
            ["restart"] = "unless-stopped",
            ["stop_grace_period"] = "10s",
            ["networks"] = new JsonArray("aspire"),
            ["expose"] = new JsonArray("22000"),
            ["ports"] = new JsonArray(string.Create(CultureInfo.InvariantCulture, $"{listen}:{service.SyncPort}:22000")),
            ["entrypoint"] = new JsonArray("/bin/sh"),
            ["command"] = new JsonArray(SyncthingComposeProfile.Arguments(service.Identity.DeviceId, compose: true).Select(item => (JsonNode?)item).ToArray()),
            ["environment"] = new JsonObject
            {
                ["SITE_CERT"] = "${" + service.Identity.Certificate.ComposeVariable + "}",
                ["SITE_KEY"] = "${" + service.Identity.PrivateKey.ComposeVariable + "}",
                ["STGUIADDRESS"] = "",
                ["SITE_CONFIGURATION"] = SyncthingConfiguration.Render(service)
            },
            ["volumes"] = new JsonArray(new JsonObject
            {
                ["type"] = "bind",
                ["target"] = "/var/syncthing",
                ["source"] = service.StorageRoot,
                ["read_only"] = "false"
            }),
            ["healthcheck"] = new JsonObject
            {
                ["test"] = new JsonArray("CMD", "curl", "-fsS", "--max-time", "2", "http://127.0.0.1:8384/rest/noauth/health"),
                ["interval"] = "10s",
                ["timeout"] = "5s",
                ["retries"] = "5",
                ["start_period"] = "5s"
            }
        };
        return JsonNode.DeepEquals(native, expected);
    }
}
