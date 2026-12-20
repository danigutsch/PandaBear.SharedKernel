using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the native Compose publisher with the site's metrics and journal declarations.</summary>
public sealed class TelemetryPublishTests
{
    [Fact]
    public async Task Publishes_declared_shared_networks_for_the_selected_services()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var source = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), token);
        var site = Path.Join(root.Path, "site.yaml");
        var output = Path.Join(root.Path, "artifacts");
        await File.WriteAllTextAsync(site, source.Replace("    type: victorialogs", "    type: victorialogs\n    externalNetworks: [edge-demo]", StringComparison.Ordinal), token);

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output, "--site", site, "--site-host", "lab-opal"]);

        // Assert
        exit.ShouldBe(0);
        var artifact = await File.ReadAllTextAsync(Path.Join(output, "docker-compose.yaml"), token);
        artifact.ShouldContain("edge-demo:", StringComparison.Ordinal);
        artifact.ShouldContain("external: true", StringComparison.Ordinal);
        var parsed = await InventoryYamlReader.ReadFile(site, token);
        var inventory = parsed.ShouldBeSuccess();
        InventoryComposeInspector.Images(inventory, "lab-opal", artifact).IsSuccess.ShouldBeTrue();
        InventoryComposeInspector.Images(inventory, "lab-opal", artifact.Replace("external: true", "external: false", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Publishes_the_declared_telemetry_storage_and_exposure()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-opal"]);

        // Assert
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
