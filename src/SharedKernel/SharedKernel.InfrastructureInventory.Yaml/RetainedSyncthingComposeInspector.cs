using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks the full dormant Compose resource against its reviewed existing-writer placement.</summary>
internal static class RetainedSyncthingComposeInspector
{
    /// <summary>Requires the dormant profile, both original mounts, three published listeners and guarded native process.</summary>
    internal static bool Matches(RetainedSyncthingService service, InventoryHost host, JsonObject native)
    {
        static JsonObject Mount(string source, string target) =>
            new() { ["type"] = "bind", ["source"] = source, ["target"] = target, ["read_only"] = "false" };
        var sync = InventoryComposeInspector.Bind(host, service.SyncNetwork, service.SyncPort);
        var expected = new JsonObject
        {
            ["image"] = SyncthingComposeProfile.Image,
            ["user"] = "1000:1000",
            ["restart"] = "unless-stopped",
            ["stop_grace_period"] = "10s",
            ["networks"] = new JsonArray("aspire"),
            ["profiles"] = new JsonArray("app"),
            ["ports"] = new JsonArray(InventoryComposeInspector.Bind(host, service.Gui.Network, service.Gui.Port) + ":8384/tcp", sync + ":22000/tcp", sync + ":22000/udp"),
            ["entrypoint"] = new JsonArray("/bin/sh"),
            ["command"] = new JsonArray(RetainedSyncthingProfile.Arguments(service, compose: true).Select(word => (JsonNode?)word).ToArray()),
            ["environment"] = new JsonObject { ["STGUIADDRESS"] = "0.0.0.0:8384" },
            ["volumes"] = new JsonArray(Mount(service.StorageRoot, "/var/syncthing"), Mount(service.ContentRoot, service.ContentTarget)),
            ["healthcheck"] = new JsonObject
            {
                ["test"] = new JsonArray("CMD", "curl", "-fsS", "--max-time", "2", "http://127.0.0.1:8384/rest/noauth/health"),
                ["interval"] = "10s",
                ["timeout"] = "5s",
                ["retries"] = "5",
                ["start_period"] = "5s"
            }
        };
        return JsonNode.DeepEquals(expected, native);
    }
}
