using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace SharedKernel.Observability;

/// <summary>Adds the telemetry of the data and RPC libraries that every host with a database shares.</summary>
public static class InfrastructureTelemetryExtensions
{
    /// <summary>The native Npgsql meter: connection-pool and command metrics.</summary>
    private const string NpgsqlSourceName = "Npgsql";

    /// <summary>Approved dimensions on exported native Npgsql metrics.</summary>
    private static readonly string[] NpgsqlMetricTagKeys =
        ["db.client.connection.pool.name", "db.client.connection.state", "db.system.name"];

    /// <summary>
    /// Adds what <c>AddApplicationDefaults</c> of SharedKernel.ServiceDefaults leaves to a host with a database: the host's own
    /// meters and activity sources, the native Npgsql meter reduced to approved dimensions, gRPC client and Entity Framework Core
    /// tracing. It also keeps OpenTelemetry the only logging provider, so formatted messages never reach the console or another
    /// default provider.
    /// </summary>
    /// <typeparam name="TBuilder">The host builder type.</typeparam>
    /// <param name="builder">The host builder, after <c>AddApplicationDefaults</c>.</param>
    /// <param name="sourceNamePatterns">The name patterns of the host's own meters and activity sources, such as <c>Company.*</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="sourceNamePatterns"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Call it once per host. It removes every logging provider registered before it, then adds the OpenTelemetry provider again; the
    /// privacy processors registered by the service defaults keep applying to it. The Npgsql view drops every tag outside the
    /// approved list, so a command text or server address never leaves the process.
    /// </remarks>
    public static TBuilder AddInfrastructureTelemetry<TBuilder>(this TBuilder builder, params string[] sourceNamePatterns)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(sourceNamePatterns);

        string[] patterns = [.. sourceNamePatterns];
        builder.Logging.ClearProviders();
        builder.Logging.AddOpenTelemetry();
        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddMeter([.. patterns, NpgsqlSourceName])
                .AddView(static instrument => instrument.Meter.Name == NpgsqlSourceName
                    ? new MetricStreamConfiguration { TagKeys = NpgsqlMetricTagKeys }
                    : null))
            .WithTracing(tracing => tracing
                .AddSource(patterns)
                .AddGrpcClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation());

        return builder;
    }
}
