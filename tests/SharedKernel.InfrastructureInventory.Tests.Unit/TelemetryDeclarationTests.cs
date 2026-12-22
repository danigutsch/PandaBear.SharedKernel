using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks native telemetry settings and their shared port, directory and credential ownership.</summary>
public sealed class TelemetryDeclarationTests
{
    private static VictoriaLogsService Logs => new("logs", "example-1", "/srv/logs", 30, 3_000_000_000,
        "writer", new("logs-password", "account.sops.yaml#password"))
    { JournalStreamFields = ["SYSLOG_IDENTIFIER"] };

    private static VictoriaMetricsService Metrics => new("metrics", "example-1", "/srv/metrics", 180) { Http = new("example-net", 8428) };

    [Theory]
    [InlineData("depth", true)]
    [InlineData("absent", false)]
    public void Requires_a_native_selector_for_each_assessed_signal(string selected, bool valid)
    {
        // Arrange
        var rules = new Dictionary<string, MetricHealthRule>(StringComparer.Ordinal)
        {
            [selected] = new(MetricDomain.Nonnegative, MetricComparison.Below, 2)
        };

        // Act
        var metrics = Metrics with
        {
            Observations = new Dictionary<string, string>(StringComparer.Ordinal) { ["depth"] = "queue_items" },
            Assessment = new MetricAssessmentPolicy(4, 0, rules)
        };

        // Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(metrics)).ShouldBeAcceptedWhen(valid);
    }

    [Theory]
    [InlineData("edge.demo-1", true)]
    [InlineData("default", false)]
    [InlineData("host", false)]
    [InlineData("none", false)]
    [InlineData("-option", false)]
    [InlineData("network/name", false)]
    public void Validates_native_external_bridge_names(string name, bool valid)
    {
        // Act
        var service = Metrics with { ExternalNetworks = [name] };

        // Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(service)).ShouldBeAcceptedWhen(valid);
        InventoryValidator.Validate(InventoryFixture.WithServices(service with { ExternalNetworks = [name, name] })).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("MONITOR_USER", "reader", true)]
    [InlineData("API_KEY", "reader", false)]
    [InlineData("lower", "reader", false)]
    [InlineData("MONITOR_USER", "", false)]
    [InlineData("MONITOR_USER", "reader:other", false)]
    [InlineData("MONITOR_USER", "%{VALUE}", false)]
    public void Scrape_usernames_are_literal_and_separate_from_encrypted_bindings(string name, string user, bool valid)
    {
        // Arrange
        var scrape = new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", new string('a', 64)), [],
            [new MetricsScrapeCredential("API_KEY", new ServicePassword("probe-token", "account.sops.yaml#token"))])
        {
            Usernames = new Dictionary<string, string>(StringComparer.Ordinal) { [name] = user }
        };

        // Act
        var result = InventoryValidator.Validate(InventoryFixture.WithServices(Metrics with { Scrape = scrape }));

        // Assert
        result.ShouldBeAcceptedWhen(valid);
    }

    [Fact]
    public void Internal_logs_and_exposed_metrics_can_share_a_host()
    {
        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs, Metrics)).Status.ShouldBe(ResultStatus.Ok);
    }

    [Fact]
    public void Requires_distinct_bind_ports_and_parameters_and_declared_credentials()
    {
        // Arrange
        var invalid = Logs with { Http = new("example-net", 8428), Password = new("metrics", "missing.sops.yaml#token") };

        // Act
        var result = InventoryValidator.Validate(InventoryFixture.WithServices(Metrics, invalid));

        // Assert
        result.ShouldReportFields("services[1].passwordParameter", "services[1].passwordSecret", "services[1].httpPort");
    }

    [Fact]
    public void Requires_positive_retention_and_an_existing_network()
    {
        // Arrange
        var invalid = Metrics with { RetentionDays = 0, Http = new("absent", 0) };

        // Act
        var result = InventoryValidator.Validate(InventoryFixture.WithServices(invalid, Logs with { MaxDiskBytes = 0 }));

        // Assert
        result.ShouldReportFields("services[0].retentionDays", "services[0].httpNetwork", "services[0].httpPort", "services[1].maxDiskBytes");
    }

    [Fact]
    public void Requires_reviewed_files_distinct_destination_names_and_declared_scrape_credentials()
    {
        // Arrange
        var hash = new string('b', 64);
        var binding = new MetricsScrapeCredential("BAD$NAME", new ServicePassword("metrics", "missing.sops.yaml#token"));
        var scrape = new MetricsScrapeConfiguration(new MetricsScrapeFile("../outside", hash),
            [new("one/targets.yml", hash), new("two/targets.yml", hash)], [binding]);
        var invalid = InventoryFixture.WithServices(Metrics with { Scrape = scrape });

        // Act
        var result = InventoryValidator.Validate(invalid);

        // Assert
        result.ShouldReportFields(
            "services[0].scrape.config", "services[0].scrape.targets",
            "services[0].scrape.credentials", "services[0].scrape.credentials.passwordParameter", "services[0].scrape.credentials.passwordSecret");
    }

    [Theory]
    [InlineData("")]
    [InlineData("operator:pass")]
    [InlineData("$ACCOUNT")]
    [InlineData("%{ACCOUNT}")]
    public void Requires_a_literal_basic_authentication_username(string username)
    {
        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs with { Username = username })).ShouldReportFields("services[0].username");
    }

    [Theory]
    [InlineData("")]
    [InlineData("SYSLOG_IDENTIFIER")]
    [InlineData("1PRIORITY")]
    [InlineData("lower_case")]
    [InlineData("UNIT,PRIORITY")]
    public void Requires_distinct_native_journal_field_names(string second)
    {
        // Act
        var invalid = Logs with { JournalStreamFields = ["SYSLOG_IDENTIFIER", second] };

        // Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(invalid)).ShouldReportFields("services[0].journalStreamFields");
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs with { JournalStreamFields = [] })).ShouldReportFields("services[0].journalStreamFields");
    }
}
