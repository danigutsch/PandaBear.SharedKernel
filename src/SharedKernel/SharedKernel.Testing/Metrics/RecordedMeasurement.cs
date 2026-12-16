namespace SharedKernel.Testing.Metrics;

/// <summary>A captured counter, histogram or gauge measurement.</summary>
/// <param name="Instrument">The instrument name.</param>
/// <param name="Value">The measured value; integral measurements are exact up to 2^53.</param>
/// <param name="Tags">The tags by name.</param>
public sealed record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags)
{
    /// <summary>Gets the name of the meter of the instrument, or an empty string for a measurement created without one.</summary>
    public string MeterName { get; init; } = string.Empty;
}
