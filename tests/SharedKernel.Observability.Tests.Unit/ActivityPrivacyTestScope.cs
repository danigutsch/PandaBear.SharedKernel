using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tracer provider with the activity privacy processor and a capturing exporter wired in, and a source to start activities from, disposed together.</summary>
internal sealed class ActivityPrivacyTestScope : IDisposable
{
    private readonly PrivacyActivityExporter exporter;
    private readonly TracerProvider provider;

    /// <summary>Builds the provider so activities started from <see cref="Source"/> pass the privacy processor before reaching <see cref="Exported"/>.</summary>
    public ActivityPrivacyTestScope()
    {
        Source = new ActivitySource($"privacy-test-{Guid.NewGuid():N}");
        exporter = new PrivacyActivityExporter(Exported);
        provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(Source.Name)
            .AddProcessor(new ActivityPrivacyProcessor())
            .AddProcessor(new SimpleActivityExportProcessor(exporter))
            .Build();
    }

    /// <summary>Gets the source to start the activities under test from.</summary>
    public ActivitySource Source { get; }

    /// <summary>Gets the activities that reached the exporter after privacy processing.</summary>
    public ConcurrentQueue<Activity> Exported { get; } = new();

    /// <summary>Flushes the provider so every stopped activity has reached the exporter.</summary>
    public void Flush() => provider.ForceFlush();

    /// <inheritdoc />
    public void Dispose()
    {
        provider.Dispose();
        exporter.Dispose();
        Source.Dispose();
    }
}
