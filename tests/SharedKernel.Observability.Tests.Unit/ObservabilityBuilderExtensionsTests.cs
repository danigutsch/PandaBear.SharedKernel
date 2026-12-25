using System.Diagnostics.Metrics;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests the host builder extension methods that configure observability.</summary>
public sealed class ObservabilityBuilderExtensionsTests
{
    [Fact]
    public void Configure_opentelemetry_can_be_called_and_returns_builder()
    {
        // Arrange
        var builder = new HostApplicationBuilder();

        // Act
        var result = builder.AddObservability();

        // Assert
        result.ShouldBeSameAs(builder);
    }

    [Fact]
    public void Add_application_version_logging_registers_hosted_service()
    {
        // Arrange
        var builder = new HostApplicationBuilder();

        // Act
        var result = builder.AddApplicationVersionLogging();
        using var host = builder.Build();
        var hostedServices = host.Services.GetServices<IHostedService>();

        // Assert
        result.ShouldBeSameAs(builder);
        hostedServices.ShouldContain(service => string.Equals(
            service.GetType().Name,
            "ApplicationVersionLoggingService",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_missing_builder_is_rejected()
    {
        // Arrange
        HostApplicationBuilder builder = null!;
        Func<object?> observability = () => builder.AddObservability();
        Func<object?> privacy = () => builder.AddTelemetryPrivacy();
        Func<object?> version = () => builder.AddApplicationVersionLogging();

        // Act, Assert
        observability.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("builder");
        privacy.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("builder");
        version.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("builder");
    }

    [Fact]
    public void Traces_and_metrics_carry_the_application_name_as_the_service_name()
    {
        // Arrange
        var builder = new HostApplicationBuilder();
        builder.AddObservability();
        using var host = builder.Build();

        // Act
        var traces = host.Services.GetRequiredService<TracerProvider>().GetResource().Attributes.ToDictionary();
        var metrics = host.Services.GetRequiredService<MeterProvider>().GetResource().Attributes.ToDictionary();

        // Assert
        traces["service.name"].ShouldBe(builder.Environment.ApplicationName);
        metrics["service.name"].ShouldBe(builder.Environment.ApplicationName);
    }

    [Fact]
    public void Metrics_of_the_runtime_are_collected()
    {
        // Arrange
        using var exporter = new DiscardingMetricExporter();
        using var reader = new BaseExportingMetricReader(exporter);
        var builder = new HostApplicationBuilder();
        builder.AddObservability();
        builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddReader(reader));
        using var host = builder.Build();
        _ = host.Services.GetRequiredService<MeterProvider>();
        using var meter = new Meter("System.Runtime");

        // Act
        var counter = meter.CreateCounter<long>("probe");

        // Assert
        counter.Enabled.ShouldBeTrue();
    }

    [Fact]
    public void Formatted_log_messages_stay_out_of_the_export_when_the_host_asked_for_them()
    {
        // Arrange
        var builder = new HostApplicationBuilder();
        builder.Logging.AddOpenTelemetry(static logging => logging.IncludeFormattedMessage = true);
        builder.AddObservability();
        using var host = builder.Build();

        // Act
        var options = host.Services.GetRequiredService<IOptionsMonitor<OpenTelemetryLoggerOptions>>().CurrentValue;

        // Assert
        options.IncludeFormattedMessage.ShouldBeFalse();
        options.IncludeScopes.ShouldBeFalse();
    }

    [Fact]
    public void Telemetry_privacy_is_registered_once_and_every_added_rule_applies()
    {
        // Arrange
        var registrations = 0;
        using var host = new PrivacyLogHost(builder =>
        {
            builder.AddTelemetryPrivacy(static name => name == "First").AddTelemetryPrivacy(static name => name == "Second");
            registrations = builder.Services.Count(static descriptor => descriptor.ServiceType.Name == "TelemetryPrivacyPolicy");
        });
        var log = LoggerMessage.Define<string, string, string>(LogLevel.Information, new EventId(3),
            "Operation for {First} and {Second} ended with {Outcome}");

        // Act
        log(host.Logger, "private", "private", "ok", null);

        // Assert
        registrations.ShouldBe(1);
        var result = host.Records.ShouldHaveSingleItem();
        result.Attributes.ShouldNotContain(static attribute => attribute.Key is "First" or "Second");
        result.ShouldHaveAttribute("Outcome", "ok");
    }

    [Theory]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData(" ", "unknown")]
    public async Task The_given_application_version_is_logged_when_the_host_starts(string version, string logged)
    {
        // Arrange
        using var provider = new CapturingLoggerProvider();
        var builder = new HostApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(provider);
        builder.AddApplicationVersionLogging(version);
        using var host = builder.Build();

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        provider.Messages.ToArray().ShouldContain(
            $"Application {builder.Environment.ApplicationName} version {logged}", StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_version_of_the_entry_assembly_is_logged_when_none_is_given()
    {
        // Arrange
        var entryVersion = Assembly.GetEntryAssembly().ShouldNotBeNull()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>().ShouldNotBeNull().InformationalVersion;
        using var provider = new CapturingLoggerProvider();
        var builder = new HostApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(provider);
        builder.AddApplicationVersionLogging();
        using var host = builder.Build();

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        provider.Messages.ToArray().ShouldContain(
            $"Application {builder.Environment.ApplicationName} version {entryVersion}", StringComparer.Ordinal);
    }
}
