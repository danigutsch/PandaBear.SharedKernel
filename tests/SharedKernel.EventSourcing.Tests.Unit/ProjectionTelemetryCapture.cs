using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Owns a private activity source and meter and captures what a runner emits on them.</summary>
internal sealed class ProjectionTelemetryCapture : IDisposable
{
    private readonly ActivitySource activitySource;
    private readonly Meter meter;
    private readonly ActivityListener activityListener;
    private readonly MeterListener meterListener;
    private readonly ConcurrentQueue<Activity> activities = new();
    private readonly ConcurrentQueue<(string Name, string? Unit, string? Description)> instruments = new();
    private readonly ConcurrentQueue<(string Instrument, long Value, Dictionary<string, object?> Tags)> measurements = new();

    /// <summary>Starts listening to a source and meter named after the test.</summary>
    public ProjectionTelemetryCapture()
    {
        var name = $"test.projection.{Guid.NewGuid():N}";
        activitySource = new ActivitySource(name);
        meter = new Meter(name);
        Telemetry = new ProjectionTelemetry(activitySource, meter, "ctx");
        activityListener = new ActivityListener
        {
            ShouldListenTo = source => ReferenceEquals(source, activitySource),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Enqueue,
        };
        ActivitySource.AddActivityListener(activityListener);
        meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (ReferenceEquals(instrument.Meter, meter))
                {
                    instruments.Enqueue((instrument.Name, instrument.Unit, instrument.Description));
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            measurements.Enqueue((instrument.Name, value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value, StringComparer.Ordinal))));
        meterListener.Start();
    }

    /// <summary>Gets the telemetry to give to the runner.</summary>
    public ProjectionTelemetry Telemetry { get; }

    /// <summary>Gets the finished activities.</summary>
    public IReadOnlyList<Activity> Activities => [.. activities];

    /// <summary>Gets the instruments of the telemetry with their unit and description.</summary>
    public IReadOnlyList<(string Name, string? Unit, string? Description)> Instruments => [.. instruments];

    /// <summary>Gets the counter measurements.</summary>
    public IReadOnlyList<(string Instrument, long Value, Dictionary<string, object?> Tags)> Measurements => [.. measurements];

    /// <inheritdoc />
    public void Dispose()
    {
        meterListener.Dispose();
        activityListener.Dispose();
        meter.Dispose();
        activitySource.Dispose();
    }
}
