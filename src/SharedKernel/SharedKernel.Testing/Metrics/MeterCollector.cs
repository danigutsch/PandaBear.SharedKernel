using System.Diagnostics.Metrics;

namespace SharedKernel.Testing.Metrics;

/// <summary>
/// An <see cref="IMeterFactory" /> that also collects the measurements of the meters it creates, isolated from other tests, or,
/// through <see cref="Attach" /> and <see cref="Listen" />, collects the measurements of meters that a host or a library created.
/// It records counters, up-down counters, histograms and gauges of every numeric type, and the values of observable instruments
/// when <see cref="RecordObservableInstruments" /> is called.
/// </summary>
public sealed class MeterCollector : IMeterFactory
{
    /// <summary>Gets the message of the exception thrown by the measurement callback while <see cref="ThrowOnMeasurement" /> is set.</summary>
    public const string ListenerFailureMessage = "listener-secret";

    private readonly List<Meter> _meters = [];
    private readonly MeterListener _listener = new();
    private readonly List<RecordedMeasurement> _measurements = [];
    private readonly IMeterFactory? _scope;

    /// <summary>Initializes a new instance of the <see cref="MeterCollector" /> class and starts listening.</summary>
    /// <param name="meterName">The name of the only meter to collect, or <see langword="null" /> to collect every meter this factory creates.</param>
    public MeterCollector(string? meterName = null)
        : this(scope: null, meterName, instrumentFilter: null, scopeIsThis: true)
    {
    }

    private MeterCollector(IMeterFactory? scope, string? meterName, Func<Instrument, bool>? instrumentFilter, bool scopeIsThis)
    {
        _scope = scope;
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            var scopeMatches = scopeIsThis
                ? ReferenceEquals(instrument.Meter.Scope, this)
                : scope is null || ReferenceEquals(instrument.Meter.Scope, scope);
            if (scopeMatches
                && (meterName is null || instrument.Meter.Name == meterName)
                && (instrumentFilter is null || instrumentFilter(instrument)))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>(Record);
        _listener.SetMeasurementEventCallback<double>(Record);
        _listener.SetMeasurementEventCallback<int>(Record);
        _listener.SetMeasurementEventCallback<short>(Record);
        _listener.SetMeasurementEventCallback<byte>(Record);
        _listener.SetMeasurementEventCallback<float>(Record);
        _listener.SetMeasurementEventCallback<decimal>(Record);
        _listener.Start();
    }

    /// <summary>Gets or sets a value indicating whether the measurement callback throws <see cref="ListenerFailureMessage" /> instead of recording.</summary>
    public bool ThrowOnMeasurement { get; set; }

    /// <summary>Gets a snapshot of the measurements recorded so far, in arrival order.</summary>
    public IReadOnlyList<RecordedMeasurement> Measurements
    {
        get
        {
            lock (_measurements)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>
    /// Collects the measurements of the meters that one host's <see cref="IMeterFactory" /> created, without creating meters of its own.
    /// </summary>
    /// <param name="meterFactory">The factory whose meters are collected, for example the one a test host resolves.</param>
    /// <param name="meterName">The name of the only meter to collect, or <see langword="null" /> for every meter of the factory.</param>
    /// <param name="instrumentFilter">Selects the instruments to collect, or <see langword="null" /> for every instrument.</param>
    /// <returns>A collector that stops listening when it is disposed; it does not dispose <paramref name="meterFactory" />.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="meterFactory" /> is <see langword="null" />.</exception>
    public static MeterCollector Attach(IMeterFactory meterFactory, string? meterName = null, Func<Instrument, bool>? instrumentFilter = null)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        return new MeterCollector(meterFactory, meterName, instrumentFilter, scopeIsThis: false);
    }

    /// <summary>
    /// Collects the measurements of every meter with the given name, whichever factory or scope created it, for example a static
    /// meter of the code under test or one of a library such as a database driver.
    /// </summary>
    /// <param name="meterName">The name of the meters to collect.</param>
    /// <param name="instrumentFilter">Selects the instruments to collect, or <see langword="null" /> for every instrument.</param>
    /// <returns>A collector that stops listening when it is disposed. Other tests that run at once and use a meter of the same name are collected too.</returns>
    /// <exception cref="ArgumentException"><paramref name="meterName" /> is <see langword="null" />, empty or whitespace.</exception>
    public static MeterCollector Listen(string meterName, Func<Instrument, bool>? instrumentFilter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(meterName);

        return new MeterCollector(scope: null, meterName, instrumentFilter, scopeIsThis: false);
    }

    /// <summary>Records the current value of every observable instrument that is collected, as one measurement each.</summary>
    public void RecordObservableInstruments() => _listener.RecordObservableInstruments();

    /// <summary>Returns the measurements of one instrument in arrival order.</summary>
    /// <param name="instrument">The instrument name.</param>
    /// <returns>The measurements, or an empty list.</returns>
    public IReadOnlyList<RecordedMeasurement> MeasurementsOf(string instrument)
    {
        lock (_measurements)
        {
            return [.. _measurements.Where(measurement => measurement.Instrument == instrument)];
        }
    }

    /// <summary>Sums the measurements of one instrument, optionally only those with one tag value.</summary>
    /// <param name="instrument">The instrument name.</param>
    /// <param name="tagName">The tag that must match, or <see langword="null" /> to sum every measurement.</param>
    /// <param name="tagValue">The value the tag must have.</param>
    /// <returns>The sum, or zero when nothing matches.</returns>
    public double Sum(string instrument, string? tagName = null, object? tagValue = null)
    {
        lock (_measurements)
        {
            return _measurements
                .Where(measurement => measurement.Instrument == instrument
                    && (tagName is null || (measurement.Tags.TryGetValue(tagName, out var value) && Equals(value, tagValue))))
                .Sum(measurement => measurement.Value);
        }
    }

    /// <summary>Returns the most recent measurement of one instrument.</summary>
    /// <param name="instrument">The instrument name.</param>
    /// <returns>The latest measurement.</returns>
    /// <exception cref="InvalidOperationException">The instrument has no measurement.</exception>
    public RecordedMeasurement Last(string instrument)
    {
        lock (_measurements)
        {
            return _measurements.LastOrDefault(measurement => measurement.Instrument == instrument)
                ?? throw new InvalidOperationException($"No measurement of the instrument '{instrument}' was recorded.");
        }
    }

    /// <summary>Returns the distinct tag names of an instrument's measurements, sorted.</summary>
    /// <param name="instrument">The instrument name.</param>
    /// <returns>The tag names, or an empty list.</returns>
    public IReadOnlyList<string> TagNames(string instrument)
    {
        lock (_measurements)
        {
            return
            [
                .. _measurements
                    .Where(measurement => measurement.Instrument == instrument)
                    .SelectMany(measurement => measurement.Tags.Keys)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>Creates a meter that belongs to this collector (or, for an attached collector, to the attached factory).</summary>
    /// <param name="options">The meter options; their scope is replaced.</param>
    /// <returns>The meter; the collector disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options" /> is <see langword="null" />.</exception>
    public Meter Create(MeterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var meter = new Meter(new MeterOptions(options.Name) { Version = options.Version, Tags = options.Tags, Scope = _scope ?? this });
        lock (_meters)
        {
            _meters.Add(meter);
        }

        return meter;
    }

    /// <summary>Stops listening and disposes the meters this collector created.</summary>
    public void Dispose()
    {
        _listener.Dispose();
        lock (_meters)
        {
            foreach (var meter in _meters)
            {
                meter.Dispose();
            }
        }
    }

    private void Record<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
        where T : struct, IConvertible
    {
        if (ThrowOnMeasurement)
        {
            throw new InvalidOperationException(ListenerFailureMessage);
        }

        var map = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            map[tag.Key] = tag.Value;
        }

        var measurement = new RecordedMeasurement(instrument.Name, Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture), map)
        {
            MeterName = instrument.Meter.Name,
        };
        lock (_measurements)
        {
            _measurements.Add(measurement);
        }
    }
}
