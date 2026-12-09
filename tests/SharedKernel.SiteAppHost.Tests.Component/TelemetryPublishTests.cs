using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests;

/// <summary>Exercises the native Compose publisher with the site's metrics and journal declarations.</summary>
public sealed class TelemetryPublishTests
{
    [Fact]
    public async Task Publishes_the_declared_telemetry_storage_and_exposure()
    {
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-opal"]);

        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("timeseries:", StringComparison.Ordinal);
        compose.ShouldContain("journal:", StringComparison.Ordinal);
        compose.ShouldContain("192.0.2.83:8431:8428", StringComparison.Ordinal);
        compose.ShouldNotContain(":9428:9428", StringComparison.Ordinal);
        compose.ShouldContain("/srv/opal/logs", StringComparison.Ordinal);
        compose.ShouldContain("-retentionPeriod=180d", StringComparison.Ordinal);
        compose.ShouldContain("-retention.maxDiskSpaceUsageBytes=3000000000", StringComparison.Ordinal);
        compose.ShouldContain("-journald.streamFields=SYSLOG_IDENTIFIER,_SYSTEMD_UNIT", StringComparison.Ordinal);
        compose.ShouldContain("${JOURNAL_PASSWORD}", StringComparison.Ordinal);
        var selected = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var images = InventoryComposeInspector.Images(selected.ShouldBeSuccess(), "lab-opal", compose).ShouldBeSuccess();
        images.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["journal", "timeseries"]);
    }
}
