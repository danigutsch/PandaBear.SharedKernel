using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the PostgreSQL server metrics that the local OpenTelemetry Collector scrapes.</summary>
public sealed class PostgreSqlServerMetricsTests
{
    [Fact]
    public async Task When_enabled_the_collector_gets_the_configuration_and_the_server_connection()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(
            ["--Aspire:Features:PostgreSqlServerMetrics=true", "--Parameters:metrics-user=monitor", "--Parameters:metrics-password=placeholder"]);
        var collector = builder.AddOpenTelemetryCollector("opentelemetry-collector");

        // Act
        var added = builder.AddPostgreSqlServerMetrics(MetricsOptions.Configure);
        var variables = await EnvironmentVariables.Of(collector.Resource);

        // Assert
        added.ShouldBeTrue();
        variables["POSTGRES_SERVER_METRICS_HOST"].ShouldBe("server");
        variables["POSTGRES_SERVER_METRICS_USER"].ShouldBe("monitor");
        variables["POSTGRES_SERVER_METRICS_PASSWORD"].ShouldBe("placeholder");
        builder.Resources.OfType<ParameterResource>().Where(parameter => parameter.Secret).Select(parameter => parameter.Name)
            .Order().ToArray().ShouldBe(["metrics-password", "metrics-user"]);
    }

    [Theory]
    [InlineData("--Aspire:Features:PostgreSqlServerMetrics=false")]
    [InlineData("--Unrelated=1")]
    public void When_not_enabled_nothing_is_added(string setting)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([setting]);
        builder.AddOpenTelemetryCollector("opentelemetry-collector");

        // Act
        var added = builder.AddPostgreSqlServerMetrics(MetricsOptions.Configure);

        // Assert
        added.ShouldBeFalse();
        builder.Resources.OfType<ParameterResource>().ShouldBeEmpty();
    }

    [Fact]
    public void An_enabled_host_without_the_collector_is_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--Aspire:Features:PostgreSqlServerMetrics=true"]);

        // Act
        Action add = () => _ = builder.AddPostgreSqlServerMetrics(MetricsOptions.Configure);

        // Assert
        add.ShouldThrow<InvalidOperationException>().Message.ShouldContain("opentelemetry-collector", StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_option_is_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        Action add = () => _ = builder.AddPostgreSqlServerMetrics(options => options.ConfigurationFile = MetricsOptions.ConfigurationFile);

        // Assert
        add.ShouldThrow<ArgumentException>();
    }
}
