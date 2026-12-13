using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>A VictoriaMetrics store with its optional published scrape configuration.</summary>
internal sealed class DeployedVictoriaMetrics(VictoriaMetricsService metrics) : DeployedService(metrics.Id, metrics.StorageRoot, metrics.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "victoria-metrics";

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/victoria-metrics-data", StorageRoot);
        if (metrics.Scrape is { } scrape)
        {
            var configuration = layout.StateRoot + "/" + MetricsScrapeFiles.PublishedDirectory(scrape);
            layout.Read("/etc/prometheus/scrape.yml", configuration + "/scrape.yml");
            layout.Read("/etc/victoriametrics/targets", configuration + "/targets");
        }

        layout.Publish("8428/tcp", metrics.Http);
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => await TelemetryReadback.Check(observer, host, metrics, container, token).ConfigureAwait(false) ? null : "restore telemetry API readiness for " + process;
}
