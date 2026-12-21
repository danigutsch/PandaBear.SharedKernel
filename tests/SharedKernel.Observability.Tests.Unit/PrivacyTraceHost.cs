using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Started host whose privacy setup is chosen by the test and whose activities reach a capturing exporter, disposed together.</summary>
internal sealed class PrivacyTraceHost : IDisposable
{
    private readonly IHost host;

    /// <summary>Builds and starts the host with <paramref name="configurePrivacy"/> applied and the capturing exporter added after it.</summary>
    /// <param name="configurePrivacy">Applies the observability and privacy registrations the test is about.</param>
    /// <param name="sourcePrefix">Prefix of the unique name of <see cref="Source"/>.</param>
    public PrivacyTraceHost(Action<HostApplicationBuilder> configurePrivacy, string sourcePrefix)
    {
        ArgumentNullException.ThrowIfNull(configurePrivacy);
        Source = new ActivitySource($"{sourcePrefix}-{Guid.NewGuid():N}");
        var builder = Host.CreateApplicationBuilder();
        configurePrivacy(builder);
        builder.Services.AddOpenTelemetry().WithTracing(tracing => tracing
            .AddSource(Source.Name)
            .AddProcessor(new SimpleActivityExportProcessor(new PrivacyActivityExporter(Exported))));
        host = builder.Build();
        host.Start();
    }

    /// <summary>Gets the source to start the activities under test from.</summary>
    public ActivitySource Source { get; }

    /// <summary>Gets the activities that reached the exporter after privacy processing.</summary>
    public ConcurrentQueue<Activity> Exported { get; } = new();

    /// <summary>Disposes the host and the source.</summary>
    public void Dispose()
    {
        host.Dispose();
        Source.Dispose();
    }
}
