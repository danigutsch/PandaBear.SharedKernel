namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Reads telemetry service placement, storage and secret references from a synthetic site.</summary>
public sealed class TelemetrySiteTests
{
    [Fact]
    public async Task Reads_metrics_and_journal_storage_from_the_site()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = result.ShouldBeSuccess();
        site.Services.Select(service => (service.Id, service.Host, service.StorageRoot)).ToArray()
            .ShouldBe([("timeseries", "lab-opal", "/srv/opal/metrics"), ("journal", "lab-opal", "/srv/opal/logs")]);
    }

    [Fact]
    public async Task Accepts_site_owned_observations_on_a_published_metrics_service()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Act
        var metrics = result.ShouldBeSuccess().Services.OfType<VictoriaMetricsService>().ShouldHaveSingleItem();

        // Assert
        metrics.Observations["queue_depth"].ShouldBe("queue_items{job=\"warehouse\"}");
    }

    [Fact]
    public async Task Accepts_site_specific_freshness_and_health_limits_for_declared_signals()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        // Act
        var loaded = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var policy = site.Services.OfType<VictoriaMetricsService>().ShouldHaveSingleItem().Assessment!;

        policy.MaxAgeSeconds.ShouldBe(45);
        policy.FutureToleranceSeconds.ShouldBe(2);
        policy.Signals["queue_depth"].Threshold.ShouldBe(12);
    }

    [Theory]
    [InlineData("maxAgeSeconds: 45", "maxAgeSeconds: -2")]
    [InlineData("futureToleranceSeconds: 2", "futureToleranceSeconds: 0.1")]
    [InlineData("signals:", "rules:")]
    [InlineData("queue_depth: {domain", "unselected: {domain")]
    [InlineData("domain: nonnegative, below: 12", "domain: many, below: 12")]
    [InlineData("domain: nonnegative, below: 12", "below: 12")]
    [InlineData("domain: nonnegative, below: 12", "domain: finite, equal: -1, below: 12")]
    [InlineData("below: 12", "above: 5")]
    [InlineData("below: 12", "atLeast: NaN")]
    [InlineData("below: 12", "equal: not-a-number")]
    [InlineData("queue_depth: {domain: nonnegative, below: 12}", "{}")]
    [InlineData("queue_depth: {domain: nonnegative, below: 12}", "[]")]
    public async Task Refuses_unknown_or_ambiguous_policy_before_contacting_the_store(string from, string to)
    {
        // Act
        var yaml = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml"), TestContext.Current.CancellationToken);

        // Assert
        InventoryYamlReader.Read(yaml.Replace(from, to, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Accepts_reviewed_scrape_configuration_and_separate_credentials()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var scrape = """
                scrape:
                  config: {path: monitoring/scrape.yml, sha256: HEX}
                  targets: [{path: monitoring/targets/apps.yml, sha256: HEX}]
                  credentials: [{variable: EXPORTER_TOKEN, parameter: probe-token, secret: telemetry.sops.yaml#probe}]
                httpNetwork: transport
            """.Replace("HEX", new string('a', 64), StringComparison.Ordinal);

        // Act
        var result = InventoryYamlReader.Read(yaml.Replace("    httpNetwork: transport", scrape, StringComparison.Ordinal));

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Allows_a_declared_public_scrape_username_alongside_encrypted_password_selectors()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        // Act
        var scrape = """
                scrape:
                  config: {path: monitoring/scrape.yml, sha256: HEX}
                  targets: []
                  usernames: {JOURNAL_USER: journal-reader}
                  credentials: [{variable: JOURNAL_KEY, parameter: probe-token, secret: telemetry.sops.yaml#probe}]
                httpNetwork: transport
            """.Replace("HEX", new string('a', 64), StringComparison.Ordinal);

        // Assert
        InventoryYamlReader.Read(yaml.Replace("    httpNetwork: transport", scrape, StringComparison.Ordinal)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("queue_depth:", "invalid-name:")]
    [InlineData("observations:", "observations: []\n    rejected:")]
    [InlineData("'queue_items{job=\"warehouse\"}'", "[]")]
    [InlineData("'queue_items{job=\"warehouse\"}'", "''")]
    [InlineData("retentionDays: 180", "retentionDays: 180.5")]
    [InlineData("httpNetwork: transport", "httpNetwork: missing")]
    [InlineData("httpNetwork: transport", "otherNetwork: transport")]
    [InlineData("maxDiskBytes: 3000000000", "maxDiskBytes: 9223372036854775808")]
    [InlineData("passwordParameter: journal-password", "plaintextPassword: literal")]
    [InlineData("journalStreamFields: [SYSLOG_IDENTIFIER, _SYSTEMD_UNIT]", "journalStreamFields: SYSLOG_IDENTIFIER")]
    public async Task Rejects_incomplete_native_settings_and_unknown_fields(string existing, string replacement)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");
        var yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        // Act
        var result = InventoryYamlReader.Read(yaml.Replace(existing, replacement, StringComparison.Ordinal));

        // Assert
        result.IsFailure.ShouldBeTrue();
    }
}
