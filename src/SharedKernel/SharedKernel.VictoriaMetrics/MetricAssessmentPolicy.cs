using System.Collections.ObjectModel;

namespace SharedKernel.VictoriaMetrics;

/// <summary>Assesses site-declared health rules against native samples at an explicit evaluation time.</summary>
public sealed class MetricAssessmentPolicy
{
    /// <summary>Creates a policy with inclusive source-time bounds and at least one named signal.</summary>
    /// <param name="maxAgeSeconds">Maximum permitted age of a source sample in seconds.</param>
    /// <param name="futureToleranceSeconds">Maximum permitted advance of a source clock in seconds.</param>
    /// <param name="signals">Required signals and their health rules.</param>
    /// <exception cref="ArgumentException">A duration is negative or the signal set is invalid.</exception>
    /// <exception cref="ArgumentNullException">The signal set is null.</exception>
    public MetricAssessmentPolicy(int maxAgeSeconds, int futureToleranceSeconds, IReadOnlyDictionary<string, MetricHealthRule> signals)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxAgeSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(futureToleranceSeconds);
        ArgumentNullException.ThrowIfNull(signals);
        if (signals.Count is 0 or > 128 || signals.Any(pair => !MetricSnapshotReader.ValidName(pair.Key) || pair.Value is null))
        {
            throw new ArgumentException("Supply one to 128 named health rules.", nameof(signals));
        }

        MaxAgeSeconds = maxAgeSeconds;
        FutureToleranceSeconds = futureToleranceSeconds;
        Signals = new ReadOnlyDictionary<string, MetricHealthRule>(new Dictionary<string, MetricHealthRule>(signals, StringComparer.Ordinal));
    }

    /// <summary>Gets the oldest admissible sample age in seconds.</summary>
    public int MaxAgeSeconds { get; }

    /// <summary>Gets the permitted amount of source clock advance in seconds.</summary>
    public int FutureToleranceSeconds { get; }

    /// <summary>Gets the required site signals and their rules.</summary>
    public IReadOnlyDictionary<string, MetricHealthRule> Signals { get; }

    /// <summary>Classifies all required signals using their underlying sample times.</summary>
    /// <param name="samples">Measurements indexed by their site observation names.</param>
    /// <param name="now">Evaluation time from the operator clock.</param>
    /// <returns>Per-signal evidence and overall health.</returns>
    /// <exception cref="ArgumentNullException">The samples are null.</exception>
    public MetricAssessment Evaluate(IReadOnlyDictionary<string, MetricSample?> samples, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var seconds = now.ToUnixTimeMilliseconds() / 1000.0;
        var states = new Dictionary<string, MetricStatus>(StringComparer.Ordinal);
        foreach (var (name, rule) in Signals)
        {
            samples.TryGetValue(name, out var sample);
            states.Add(name, Timely(sample, seconds) ? rule.Evaluate(sample!.Value) : MetricStatus.Unknown);
        }

        return new MetricAssessment(new ReadOnlyDictionary<string, MetricStatus>(states));
    }

    private bool Timely(MetricSample? sample, double now)
    {
        if (sample is null || !double.IsFinite(sample.Value) || !double.IsFinite(sample.Timestamp))
        {
            return false;
        }

        var age = now - sample.Timestamp;
        return age >= -FutureToleranceSeconds && age <= MaxAgeSeconds;
    }
}
