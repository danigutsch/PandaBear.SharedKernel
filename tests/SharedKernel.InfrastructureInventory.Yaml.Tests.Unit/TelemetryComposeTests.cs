namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Checks native Compose placement, authentication, health and immutable scrape mounts before deployment.</summary>
public sealed class TelemetryComposeTests
{
    private const string Compose = """
        services:
          timeseries:
            image: docker.io/victoriametrics/victoria-metrics@sha256:f60dc268b54ecf87f6e09d740c2b732838aa9193090cc741417c9f6386a130df
            command: ['-storageDataPath=/victoria-metrics-data', '-retentionPeriod=180d', '-opentelemetry.usePrometheusNaming']
            expose: ['8428']
            ports: ['192.0.2.83:8431:8428']
            volumes:
              - {type: bind, target: /victoria-metrics-data, source: /srv/opal/metrics, read_only: false}
            restart: unless-stopped
            stop_grace_period: 30s
            healthcheck:
              test: [CMD, wget, -qO, /dev/null, 'http://127.0.0.1:8428/health']
              interval: 30s
              timeout: 5s
              retries: 3
              start_period: 0s
            networks: [aspire]
          journal:
            image: docker.io/victoriametrics/victoria-logs@sha256:251121fa882af99b95ba0c230a4a2f412ea602d2698c64a96c58dc9842bb755d
            command: ['-storageDataPath=/victoria-logs-data', '-retentionPeriod=30d', '-retention.maxDiskSpaceUsageBytes=3000000000', '-httpAuth.username=log-writer', '-httpAuth.password=%{VL_PASSWORD}', '-journald.streamFields=SYSLOG_IDENTIFIER,_SYSTEMD_UNIT']
            environment: {VL_PASSWORD: '${JOURNAL_PASSWORD}'}
            expose: ['9428']
            volumes: [{type: bind, target: /victoria-logs-data, source: /srv/opal/logs, read_only: false}]
            restart: unless-stopped
            stop_grace_period: 30s
            networks: [aspire]
        networks: {aspire: {driver: bridge}}
        """;

    [Theory]
    [InlineData("180d", "181d")]
    [InlineData("f60dc268", "00000000")]
    [InlineData("251121fa", "00000000")]
    [InlineData("30s", "1s")]
    [InlineData(" timeout: 5s", " timeout: 6s")]
    [InlineData(" start_period: 0s", " start_period: 1s")]
    [InlineData(" retries: 3", " retries: 1")]
    [InlineData(" wget,", " cat,")]
    [InlineData("192.0.2.83", "192.0.2.84")]
    [InlineData("3000000000", "3000000001")]
    [InlineData("JOURNAL_PASSWORD", "METRICS_PASSWORD")]
    [InlineData("'-httpAuth.password=%{VL_PASSWORD}'", "'-httpAuth.password=plain'")]
    [InlineData("SYSLOG_IDENTIFIER,_SYSTEMD_UNIT", "SYSLOG_IDENTIFIER")]
    [InlineData("expose: ['9428']", "expose: ['9428']\n    ports: ['9428:9428']")]
    [InlineData("environment: {VL_PASSWORD:", "environment: {EXTRA: value, VL_PASSWORD:")]
    [InlineData("source: /srv/opal/logs", "source: /srv/opal/metrics")]
    [InlineData("volumes: [{", "volumes: []\n    unclaimed: [{")]
    [InlineData("read_only: false", "read_only: true")]
    public async Task Validates_native_arguments_and_rejects_host_or_credential_drift(string before, string after)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = result.ShouldBeSuccess();

        InventoryComposeInspector.Images(site, "lab-opal", Compose).IsSuccess.ShouldBeTrue();
        InventoryComposeInspector.Images(site, "lab-opal", Compose.Replace(before, after, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Requires_both_reviewed_read_only_mounts_and_the_declared_runtime_substitution()
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "telemetry.yaml");

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = result.ShouldBeSuccess();
        var metrics = (VictoriaMetricsService)site.Services[0];
        var scrape = new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", new string('a', 64)),
            [new MetricsScrapeFile("targets/app.yml", new string('b', 64))], [new MetricsScrapeCredential("USER_KEY", new ServicePassword("probe-token", "telemetry.sops.yaml#probe"))]);
        var declaration = site with { Services = [metrics with { Scrape = scrape }, site.Services[1]] };
        var location = "./" + MetricsScrapeFiles.PublishedDirectory(scrape);
        var artifact = Compose.Replace("'-opentelemetry.usePrometheusNaming']", "'-opentelemetry.usePrometheusNaming', '-promscrape.config=/etc/prometheus/scrape.yml', '-promscrape.configCheckInterval=1m', '-promscrape.fileSDCheckInterval=15s']", StringComparison.Ordinal)
            .Replace("    expose: ['8428']", "    environment: {SITE_SCRAPE_PROBE_TOKEN: '${PROBE_TOKEN}'}\n    expose: ['8428']", StringComparison.Ordinal)
            .Replace("source: /srv/opal/metrics, read_only: false}", "source: /srv/opal/metrics, read_only: false}\n"
                + $"      - {{type: bind, target: /etc/prometheus/scrape.yml, source: {location}/scrape.yml, read_only: true}}\n"
                + $"      - {{type: bind, target: /etc/victoriametrics/targets, source: {location}/targets, read_only: true}}", StringComparison.Ordinal);

        InventoryComposeInspector.Images(declaration, "lab-opal", artifact).IsSuccess.ShouldBeTrue();
        InventoryComposeInspector.Images(declaration, "lab-opal", artifact.Replace("read_only: true", "read_only: false", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
        InventoryComposeInspector.Images(declaration, "lab-opal", artifact.Replace(location + "/targets", "./unreviewed", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
        InventoryComposeInspector.Images(declaration, "lab-opal", artifact.Replace("${PROBE_TOKEN}", "inline", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
