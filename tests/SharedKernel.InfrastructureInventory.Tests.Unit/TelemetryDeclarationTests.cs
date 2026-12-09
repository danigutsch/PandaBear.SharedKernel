using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests;

/// <summary>Checks native telemetry settings and their shared port, directory and credential ownership.</summary>
public sealed class TelemetryDeclarationTests
{
    private static VictoriaLogsService Logs => new("logs", "example-1", "/srv/logs", 30, 3_000_000_000,
        "writer", new("logs-password", "account.sops.yaml#password"))
    { JournalStreamFields = ["SYSLOG_IDENTIFIER"] };

    private static VictoriaMetricsService Metrics => new("metrics", "example-1", "/srv/metrics", 180) { Http = new("example-net", 8428) };

    [Fact]
    public void Internal_logs_and_exposed_metrics_can_share_a_host()
    {
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs, Metrics)).Status.ShouldBe(ResultStatus.Ok);
    }

    [Fact]
    public void Requires_distinct_bind_ports_and_parameters_and_declared_credentials()
    {
        var invalid = Logs with { Http = new("example-net", 8428), Password = new("metrics", "missing.sops.yaml#token") };
        var errors = InventoryValidator.Validate(InventoryFixture.WithServices(Metrics, invalid)).ValidationErrors().Keys;

        errors.ShouldContain("services[1].passwordParameter");
        errors.ShouldContain("services[1].passwordSecret");
        errors.ShouldContain("services[1].httpPort");
    }

    [Fact]
    public void Requires_positive_retention_and_an_existing_network()
    {
        var invalid = Metrics with { RetentionDays = 0, Http = new("absent", 0) };
        var errors = InventoryValidator.Validate(InventoryFixture.WithServices(invalid, Logs with { MaxDiskBytes = 0 })).ValidationErrors().Keys;

        errors.ShouldContain("services[0].retentionDays");
        errors.ShouldContain("services[0].httpNetwork");
        errors.ShouldContain("services[0].httpPort");
        errors.ShouldContain("services[1].maxDiskBytes");
    }

    [Theory]
    [InlineData("")]
    [InlineData("operator:pass")]
    [InlineData("$ACCOUNT")]
    [InlineData("%{ACCOUNT}")]
    public void Requires_a_literal_basic_authentication_username(string username)
    {
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs with { Username = username })).ValidationErrors().Keys
            .ShouldContain("services[0].username");
    }

    [Theory]
    [InlineData("")]
    [InlineData("SYSLOG_IDENTIFIER")]
    [InlineData("1PRIORITY")]
    [InlineData("lower_case")]
    [InlineData("UNIT,PRIORITY")]
    public void Requires_distinct_native_journal_field_names(string second)
    {
        var invalid = Logs with { JournalStreamFields = ["SYSLOG_IDENTIFIER", second] };

        InventoryValidator.Validate(InventoryFixture.WithServices(invalid)).ValidationErrors().Keys.ShouldContain("services[0].journalStreamFields");
        InventoryValidator.Validate(InventoryFixture.WithServices(Logs with { JournalStreamFields = [] })).ValidationErrors().Keys
            .ShouldContain("services[0].journalStreamFields");
    }
}
