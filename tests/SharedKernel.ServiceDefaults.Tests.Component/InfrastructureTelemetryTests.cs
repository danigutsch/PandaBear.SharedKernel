using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using SharedKernel.Observability;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests the telemetry that <see cref="InfrastructureTelemetryExtensions.AddInfrastructureTelemetry{TBuilder}"/> adds.</summary>
public sealed class InfrastructureTelemetryTests
{
    [Theory]
    [InlineData("Acme.Orders", "acme.orders.placed")]
    [InlineData("Npgsql", "db.client.connection.count")]
    public void Host_meters_and_the_database_meter_are_exported(string meterName, string instrumentName)
    {
        // Arrange
        var exported = new ConcurrentQueue<string>();
        using var meter = new Meter(meterName);
        var counter = meter.CreateCounter<long>(instrumentName);
        using var host = TelemetryHost.Build(builder => builder.Services.AddOpenTelemetry().WithMetrics(metrics =>
            metrics.AddReader(new PeriodicExportingMetricReader(new RecordingMetricExporter(exported)))));

        var provider = host.Services.GetRequiredService<MeterProvider>();

        // Act
        counter.Add(1);
        provider.ForceFlush();

        // Assert
        exported.ShouldContain(instrumentName, StringComparer.Ordinal);
    }

    [Fact]
    public void An_unrelated_meter_is_not_exported()
    {
        // Arrange
        var exported = new ConcurrentQueue<string>();
        using var meter = new Meter("Unrelated.Library");
        var counter = meter.CreateCounter<long>("unrelated.count");
        using var host = TelemetryHost.Build(builder => builder.Services.AddOpenTelemetry().WithMetrics(metrics =>
            metrics.AddReader(new PeriodicExportingMetricReader(new RecordingMetricExporter(exported)))));

        var provider = host.Services.GetRequiredService<MeterProvider>();

        // Act
        counter.Add(1);
        provider.ForceFlush();

        // Assert
        exported.ShouldNotContain("unrelated.count", StringComparer.Ordinal);
    }

    [Fact]
    public void Npgsql_metrics_keep_only_the_approved_dimensions()
    {
        // Arrange
        var tags = new ConcurrentQueue<string>();
        using var meter = new Meter("Npgsql");
        var counter = meter.CreateCounter<long>("db.client.connection.count");
        using var host = TelemetryHost.Build(builder => builder.Services.AddOpenTelemetry().WithMetrics(metrics =>
            metrics.AddReader(new PeriodicExportingMetricReader(new RecordingMetricExporter(new ConcurrentQueue<string>(), tags)))));

        var provider = host.Services.GetRequiredService<MeterProvider>();

        // Act
        counter.Add(1, new KeyValuePair<string, object?>("db.system.name", "postgresql"), new KeyValuePair<string, object?>("server.address", "10.0.0.1"));
        provider.ForceFlush();

        // Assert
        tags.ShouldContain("db.system.name", StringComparer.Ordinal);
        tags.ShouldNotContain("server.address", StringComparer.Ordinal);
    }

    [Fact]
    public void Host_activity_sources_are_traced()
    {
        // Arrange
        using var exporter = new RecordingActivityExporter();
        using var source = new ActivitySource("Acme.Orders");
        using var host = TelemetryHost.Build(builder => builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddProcessor(new SimpleActivityExportProcessor(exporter))));

        var provider = host.Services.GetRequiredService<TracerProvider>();

        // Act
        using (source.StartActivity("place"))
        {
        }

        provider.ForceFlush();

        // Assert
        exporter.Exported.Select(static activity => activity.OperationName).ShouldContain("place");
    }

    [Fact]
    public void OpenTelemetry_is_the_only_logging_provider()
    {
        // Arrange
        using var host = TelemetryHost.Build();

        // Act
        var providers = host.Services.GetServices<ILoggerProvider>().Select(static provider => provider.GetType().Name).ToArray();

        // Assert
        providers.ShouldBe(["OpenTelemetryLoggerProvider"]);
    }

    [Fact]
    public void The_extension_requires_its_arguments()
    {
        // Arrange
        Action noBuilder = () => _ = InfrastructureTelemetryExtensions.AddInfrastructureTelemetry<HostApplicationBuilder>(null!);
        Action noPatterns = () => _ = Host.CreateApplicationBuilder().AddInfrastructureTelemetry(null!);

        // Act
        var builder = noBuilder.ShouldThrow<ArgumentNullException>();
        var patterns = noPatterns.ShouldThrow<ArgumentNullException>();

        // Assert
        builder.ParamName.ShouldBe("builder");
        patterns.ParamName.ShouldBe("sourceNamePatterns");
    }
}
