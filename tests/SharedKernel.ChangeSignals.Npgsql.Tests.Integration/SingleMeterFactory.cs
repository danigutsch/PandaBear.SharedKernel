using System.Diagnostics.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>A meter factory of one test that sums what the counters of its meters record, by instrument name and tag value.</summary>
internal sealed class SingleMeterFactory : IMeterFactory
{
    private readonly Lock gate = new();
    private readonly List<Meter> meters = [];
    private readonly Dictionary<string, long> totals = new(StringComparer.Ordinal);
    private readonly MeterListener listener = new();

    /// <summary>Creates the factory and starts listening to the meters it creates.</summary>
    public SingleMeterFactory()
    {
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            lock (gate)
            {
                if (meters.Contains(instrument.Meter))
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>(Record);
        listener.Start();
    }

    /// <inheritdoc />
    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(options);
        lock (gate)
        {
            meters.Add(meter);
        }

        return meter;
    }

    /// <summary>Returns the sum recorded under an instrument name followed by its tags, such as <c>name[tag=value]</c>.</summary>
    /// <param name="series">The instrument name and tags.</param>
    /// <returns>The sum, or zero when nothing was recorded.</returns>
    public long Total(string series)
    {
        lock (gate)
        {
            return totals.GetValueOrDefault(series);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        listener.Dispose();
        lock (gate)
        {
            meters.ForEach(static meter => meter.Dispose());
        }
    }

    private void Record(Instrument instrument, long measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        var series = instrument.Name;
        foreach (var tag in tags)
        {
            series += $"[{tag.Key}={tag.Value}]";
        }

        lock (gate)
        {
            totals[series] = totals.GetValueOrDefault(series) + measurement;
        }
    }
}
