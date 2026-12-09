namespace SharedKernel.VictoriaMetrics;

/// <summary>A finite measurement paired with its source sample time.</summary>
/// <param name="Value">Value returned by the site's selector.</param>
/// <param name="Timestamp">Unix timestamp of the underlying sample in seconds.</param>
public sealed record MetricSample(double Value, double Timestamp);
