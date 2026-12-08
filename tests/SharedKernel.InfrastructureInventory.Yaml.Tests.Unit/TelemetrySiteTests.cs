namespace SharedKernel.InfrastructureInventory.Yaml.Tests;

/// <summary>Reads telemetry service placement, storage and secret references from a synthetic site.</summary>
public sealed class TelemetrySiteTests
{
    [Fact]
    public async Task Reads_metrics_and_journal_storage_from_the_site()
    {
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        var site = result.ShouldBeSuccess();
        site.Services.Select(service => (service.Id, service.Host, service.StorageRoot)).ToArray()
            .ShouldBe([("timeseries", "lab-opal", "/srv/opal/metrics"), ("journal", "lab-opal", "/srv/opal/logs")]);
    }

    [Theory]
    [InlineData("retentionDays: 180", "retentionDays: 180.5")]
    [InlineData("httpNetwork: transport", "httpNetwork: missing")]
    [InlineData("httpNetwork: transport", "otherNetwork: transport")]
    [InlineData("maxDiskBytes: 3000000000", "maxDiskBytes: 9223372036854775808")]
    [InlineData("passwordParameter: journal-password", "plaintextPassword: literal")]
    [InlineData("journalStreamFields: [SYSLOG_IDENTIFIER, _SYSTEMD_UNIT]", "journalStreamFields: SYSLOG_IDENTIFIER")]
    public async Task Rejects_incomplete_native_settings_and_unknown_fields(string existing, string replacement)
    {
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        var result = InventoryYamlReader.Read(yaml.Replace(existing, replacement, StringComparison.Ordinal));

        result.IsFailure.ShouldBeTrue();
    }
}
