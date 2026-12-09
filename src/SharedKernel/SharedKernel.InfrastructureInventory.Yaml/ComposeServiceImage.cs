using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Matches a native service image and settings against its provider contract.</summary>
internal static class ComposeServiceImage
{
    /// <summary>Checks a standalone service and returns its approved digest reference.</summary>
    internal static string? Read(Inventory inventory, InventoryHost host, InventoryService service, JsonObject content)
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
            RetainedSyncthingService retained => RetainedSyncthingComposeInspector.Matches(retained, host, content),
            SyncthingService sync => SyncthingComposeInspector.Matches(sync, host, content),
            VictoriaMetricsService or VictoriaLogsService => TelemetryComposeInspector.Matches(host, service, content, image),
            _ => ForgejoComposeContract.Matches(inventory, host, service, content, repository)
        };
        return matches ? image : null;
    }
}
