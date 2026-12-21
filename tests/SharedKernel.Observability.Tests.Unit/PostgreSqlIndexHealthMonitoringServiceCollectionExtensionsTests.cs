using SharedKernel.Observability.Npgsql;
using SharedKernel.Testing;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests validation and service registration performed by AddPostgreSqlIndexHealthMonitoring.</summary>
[TestScope(TestScope.Unit)]
[Trait(TestTraits.ComponentName, TestTraits.PostgreSqlObservabilityComponent)]
public sealed class PostgreSqlIndexHealthMonitoringServiceCollectionExtensionsTests
{
    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_registers_one_hosted_service_for_multiple_databases()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        registration.Add(
        [
            "Host=localhost;Database=admin;Username=monitor;Password=test-only",
            "Host=localhost;Database=catalog;Username=monitor;Password=test-only",
        ]);

        // Assert
        registration.HostedServiceCount.ShouldBe(1);
        registration.HostedServiceImplementationType.ShouldBe(typeof(PostgreSqlIndexHealthHostedService));
        registration.RegisteredConnectionCount.ShouldBe(2);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_second_registration()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Registered(
        ["Host=localhost;Database=admin;Username=monitor;Password=test-only"]);

        // Act
        Action registerAgain = () => registration.Add(
            ["Host=localhost;Database=catalog;Username=monitor;Password=test-only"],
            new PostgreSqlIndexHealthMonitoringOptions());

        // Assert
        registerAgain.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_an_empty_connection_set()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add([]);
        var exception = register.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("dedicated connection strings", StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_whitespace_connection_string()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add([" "]);
        var exception = register.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("dedicated connection strings", StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_does_not_expose_invalid_connection_string_values()
    {
        // Arrange
        const string sentinelSecret = "sentinel-secret-must-not-appear";
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add(
            [$"Host=localhost;Password={sentinelSecret};unsupported-key=true"]);
        var exception = register.ShouldThrow<ArgumentException>();

        // Assert
        exception.ToString().ShouldNotContain(sentinelSecret, StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_polling_interval_below_one_minute()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add(
            ["Host=localhost;Database=admin;Username=monitor;Password=test-only"],
            new PostgreSqlIndexHealthMonitoringOptions { PollingInterval = TimeSpan.FromSeconds(59) });
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("invalid polling interval", StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_polling_interval_above_one_day()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add(
            ["Host=localhost;Database=admin;Username=monitor;Password=test-only"],
            new PostgreSqlIndexHealthMonitoringOptions { PollingInterval = TimeSpan.FromDays(1).Add(TimeSpan.FromSeconds(1)) });
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("invalid polling interval", StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_command_timeout_above_five_minutes()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add(
            ["Host=localhost;Database=admin;Username=monitor;Password=test-only"],
            new PostgreSqlIndexHealthMonitoringOptions { CommandTimeout = TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)) });
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("command timeout", StringComparison.Ordinal);
    }

    [Fact]
    public void AddPostgreSqlIndexHealthMonitoring_rejects_a_zero_command_timeout()
    {
        // Arrange
        var registration = PostgreSqlIndexHealthMonitoringRegistrationScope.Empty();

        // Act
        Action register = () => registration.Add(
            ["Host=localhost;Database=admin;Username=monitor;Password=test-only"],
            new PostgreSqlIndexHealthMonitoringOptions { CommandTimeout = TimeSpan.Zero });
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("command timeout", StringComparison.Ordinal);
    }
}
