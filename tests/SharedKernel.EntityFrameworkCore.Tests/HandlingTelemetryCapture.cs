using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Owns a private activity source and meter and captures what an integration event handler emits on them.</summary>
internal sealed class HandlingTelemetryCapture : IDisposable
{
    private readonly ActivitySource activitySource;
    private readonly Meter meter;
    private readonly ActivityListener activityListener;
    private readonly MeterListener meterListener;
    private readonly ConcurrentQueue<Activity> activities = new();
    private readonly ConcurrentQueue<(string Instrument, string Outcome)> measurements = new();

    /// <summary>Starts listening to a source and meter named after the test.</summary>
    public HandlingTelemetryCapture()
    {
        var name = $"test.handling.{Guid.NewGuid():N}";
        activitySource = new ActivitySource(name);
        meter = new Meter(name);
        Telemetry = new IntegrationEventHandlingTelemetry(activitySource, meter, "ctx");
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
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key.EndsWith(".outcome", StringComparison.Ordinal))
                {
                    measurements.Enqueue((instrument.Name, (string)tag.Value!));
                }
            }
        });
        meterListener.Start();
    }

    /// <summary>Gets the telemetry to give to the handler.</summary>
    public IntegrationEventHandlingTelemetry Telemetry { get; }

    /// <summary>Gets the finished activities.</summary>
    public IReadOnlyList<Activity> Activities => [.. activities];

    /// <summary>Gets the outcome tags of the measurements of one instrument, in order.</summary>
    /// <param name="instrument">The instrument name.</param>
    public IReadOnlyList<string> Outcomes(string instrument) => [.. measurements.Where(m => m.Instrument == instrument).Select(m => m.Outcome)];

    /// <inheritdoc />
    public void Dispose()
    {
        meterListener.Dispose();
        activityListener.Dispose();
        meter.Dispose();
        activitySource.Dispose();
    }
}
