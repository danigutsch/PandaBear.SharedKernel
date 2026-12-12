using System.Diagnostics.Metrics;

namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// Reads an observable gauge only from the meters one meter factory created, as
/// <c>MetricCollector&lt;double&gt;(meterFactory, meterName, instrumentName)</c> of Microsoft.Extensions.Diagnostics.Testing does, without
/// that package: a meter that a factory creates has the factory as its scope.
/// </summary>
internal sealed class ScopedGaugeReader : IDisposable
{
    private readonly MeterListener listener = new();
    private readonly List<(double Value, IReadOnlyDictionary<string, object?> Tags)> readings = [];

    /// <summary>Starts listening to the gauge of the factory's meter.</summary>
    /// <param name="meterFactory">The meter factory whose meters are read.</param>
    /// <param name="meterName">The meter name.</param>
    /// <param name="instrumentName">The gauge name.</param>
    public ScopedGaugeReader(IMeterFactory meterFactory, string meterName, string instrumentName)
    {
        listener.InstrumentPublished = (instrument, owner) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meterFactory)
                && instrument.Meter.Name == meterName
                && instrument.Name == instrumentName)
            {
                owner.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, value, tags, _) =>
        {
            var recorded = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var tag in tags)
            {
                recorded[tag.Key] = tag.Value;
            }

            readings.Add((value, recorded));
        });
        listener.Start();
    }

    /// <summary>Observes the gauge now.</summary>
    /// <returns>The readings of this observation.</returns>
    public IReadOnlyList<(double Value, IReadOnlyDictionary<string, object?> Tags)> Read()
    {
        readings.Clear();
        listener.RecordObservableInstruments();
        return [.. readings];
    }

    /// <inheritdoc />
    public void Dispose() => listener.Dispose();
}
