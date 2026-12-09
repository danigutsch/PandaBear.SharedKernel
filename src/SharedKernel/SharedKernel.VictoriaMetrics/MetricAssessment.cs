namespace SharedKernel.VictoriaMetrics;

/// <summary>Reports the status of each required signal and the combined health of those observations.</summary>
public sealed class MetricAssessment
{
    /// <summary>Combines the statuses of all required signals.</summary>
    internal MetricAssessment(IReadOnlyDictionary<string, MetricStatus> signals)
    {
        Signals = signals;
        Status = signals.Values.Any(state => state is MetricStatus.Unknown or MetricStatus.Invalid)
            ? MetricStatus.Unknown
            : signals.Values.Contains(MetricStatus.Unhealthy) ? MetricStatus.Unhealthy : MetricStatus.Healthy;
    }

    /// <summary>Gets the result for each signal in the site's policy.</summary>
    public IReadOnlyDictionary<string, MetricStatus> Signals { get; }

    /// <summary>Gets the overall result. Every required signal needs admissible, timely evidence for a known result.</summary>
    public MetricStatus Status { get; }
}
