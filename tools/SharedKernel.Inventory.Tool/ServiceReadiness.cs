using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Independent application-level checks for deployed services.</summary>
internal static class ServiceReadiness
{
    /// <summary>Checks the selected service through its native application endpoint.</summary>
    internal static async Task<string?> Check(IProcessRunner observer, InventoryHost host, InventoryService service, string container, CancellationToken token)
        => service switch
        {
            ForgejoService forge => await ForgejoReady(observer, host, forge, token).ConfigureAwait(false) ? null : "restore Forgejo API readiness for " + service.Id,
            SyncthingService sync => await SyncthingReadback.Check(observer, sync, container, token).ConfigureAwait(false) ? null : "restore Syncthing control settings for " + service.Id,
            RestServerService rest => await RestServerReadback.Check(observer, host, rest, container, token).ConfigureAwait(false) ? null : "restore protected REST repository readiness for " + service.Id,
            VictoriaMetricsService or VictoriaLogsService => await TelemetryReadback.Check(observer, host, service, container, token).ConfigureAwait(false) ? null : "restore telemetry API readiness for " + service.Id,
            _ => null,
        };

    private static async Task<bool> ForgejoReady(IProcessRunner observer, InventoryHost host, ForgejoService forge, CancellationToken token)
    {
        var ip = host.Addresses.Single(entry => entry.NetworkId == forge.HttpNetwork).Value;
        var url = new UriBuilder("http", ip, forge.HttpPort, "api/v1/version").Uri.AbsoluteUri;
        var response = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--fail", "--silent", "--max-time", "10", url], token).ConfigureAwait(false);
        return response.IsSuccess && VersionAvailable(response.Value);
    }

    private static bool VersionAvailable(string response)
    {
        try
        {
            using var json = JsonDocument.Parse(response);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("version", out var version)
                && version.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(version.GetString());
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
