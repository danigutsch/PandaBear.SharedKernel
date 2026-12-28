using System.Diagnostics.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>
/// Keeps the instruments that the thread of a test publishes on the meter of the listener, so that a listener of another
/// test, which uses a meter of the same name, does not count.
/// </summary>
internal sealed class PublishedInstruments : IDisposable
{
    private readonly MeterListener listener = new();
    private readonly List<Instrument> instruments = [];
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly bool watching;

    private PublishedInstruments()
    {
        listener.InstrumentPublished = Keep;
        listener.Start();

        // WHY: starting a meter listener publishes every instrument that already exists, also those of other tests.
        watching = true;
    }

    /// <summary>Gets the kept instruments in the order they were created.</summary>
    public IReadOnlyList<Instrument> Instruments => instruments;

    /// <summary>Starts keeping the instruments that the calling thread creates from now on.</summary>
    /// <returns>The watch.</returns>
    public static PublishedInstruments Watching() => new();

    /// <summary>Returns the name, the unit and the description of each kept instrument.</summary>
    /// <returns>One line for each instrument.</returns>
    public IReadOnlyList<string> Described() => [.. instruments.Select(static instrument => $"{instrument.Name} {instrument.Unit}: {instrument.Description}")];

    /// <inheritdoc />
    public void Dispose() => listener.Dispose();

    private void Keep(Instrument instrument, MeterListener meterListener)
    {
        if (watching && Environment.CurrentManagedThreadId == thread && instrument.Meter.Name == PostgreSqlChangeSignalTelemetry.MeterName)
        {
            instruments.Add(instrument);
            meterListener.EnableMeasurementEvents(instrument);
        }
    }
}
