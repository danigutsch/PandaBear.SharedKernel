using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>The pure decisions of the analyzer regression gate.</summary>
internal static partial class AnalyzerRegressionGate
{
    /// <summary>The paired ratio that the timing gate compares. Changing it needs a new collection of the baseline.</summary>
    public const AnalyzerTimingMetric TimingMetric = AnalyzerTimingMetric.PairedCpuRatio;

    /// <summary>Largest allowed ratio of the measured gate metric to its baseline value.</summary>
    public const double MaximumCompilerOverheadRatio = 1.5;

    /// <summary>Largest allowed ratio of measured allocations to baseline allocations.</summary>
    public const double MaximumAllocationRatio = 1.2;

    /// <summary>Tests whether two baselines were measured with the same runtime release, platform, workload settings, gate metric and limits.</summary>
    /// <param name="baseline">The recorded baseline.</param>
    /// <param name="settings">The settings of this process, or of another baseline.</param>
    public static bool IsComparable(AnalyzerRegressionBaseline baseline, AnalyzerRegressionBaseline settings) =>
        baseline.SchemaVersion == settings.SchemaVersion
        && SameRuntimeRelease(baseline.Runtime, settings.Runtime)
        && baseline.OperatingSystem == settings.OperatingSystem
        && baseline.Architecture == settings.Architecture
        && baseline.DotnetTieredCompilation == settings.DotnetTieredCompilation
        && baseline.ComPlusTieredCompilation == settings.ComPlusTieredCompilation
        && baseline.SourceCounts is not null
        && settings.SourceCounts is not null
        && baseline.SourceCounts.SequenceEqual(settings.SourceCounts)
        && HasSameMeasurementSettings(baseline, settings);

    /// <summary>
    /// Tests whether two runtime descriptions name the same release, so that servicing patches of one major and minor version compare.
    /// A description that does not name a release, such as <c>.NET 11.0.1</c>, compares by its full text.
    /// </summary>
    /// <param name="baseline">The runtime description of the baseline.</param>
    /// <param name="current">The runtime description of this process, or of another baseline.</param>
    internal static bool SameRuntimeRelease(string baseline, string current) =>
        RuntimeRelease().Match(baseline) is { Success: true } release
            ? RuntimeRelease().Match(current) is { Success: true } other
                && release.Groups["release"].Value == other.Groups["release"].Value
            : baseline == current;

    [GeneratedRegex(@"^\.NET (?<release>\d+\.\d+)\.\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex RuntimeRelease();

    /// <summary>Compares one measurement of a suite with the baseline entry of that suite.</summary>
    /// <param name="baseline">The baseline, for its gate metric and limits.</param>
    /// <param name="expected">The baseline entry of the suite.</param>
    /// <param name="actual">The measurement.</param>
    public static AnalyzerSuiteVerdict Evaluate(
        AnalyzerRegressionBaseline baseline,
        AnalyzerRegressionMeasurement expected,
        AnalyzerRegressionMeasurement actual)
    {
        var reference = expected.CompilerComparison?.GatedRatio(baseline.GateMetric);
        if (expected.AllocatedBytes <= 0 || reference is not { } referenceRatio || !double.IsFinite(referenceRatio) || referenceRatio <= 0)
        {
            return new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, "the baseline entry has no usable allocation or " + baseline.GateMetric + " value");
        }

        if (expected.Diagnostics != actual.Diagnostics)
        {
            return new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, string.Create(
                CultureInfo.InvariantCulture, $"diagnostic count {actual.Diagnostics} differs from the baseline count {expected.Diagnostics}"));
        }

        var allocationLimit = expected.AllocatedBytes * baseline.MaximumAllocationRatio;
        if (actual.AllocatedBytes > allocationLimit)
        {
            return new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, string.Create(
                CultureInfo.InvariantCulture, $"allocated bytes {actual.AllocatedBytes} exceed {allocationLimit:F0}"));
        }

        var limit = referenceRatio * baseline.MaximumCompilerOverheadRatio;
        return actual.CompilerComparison.GatedRatio(baseline.GateMetric) is { } measured && double.IsFinite(measured) && measured > 0 && measured <= limit
            ? new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Passed, string.Empty)
            : new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.TimingExceeded, string.Create(
                CultureInfo.InvariantCulture, $"{baseline.GateMetric} {FormatRatio(actual, baseline.GateMetric)} exceeds {limit:F3}"));
    }

    /// <summary>Decides whether a suite fails the check: a timing-only breach fails only when the retry does not pass either.</summary>
    /// <param name="first">The outcome of the first measurement.</param>
    /// <param name="retry">The outcome of the second measurement, or null when the suite was measured once.</param>
    public static bool Fails(AnalyzerSuiteOutcome first, AnalyzerSuiteOutcome? retry) => first switch
    {
        AnalyzerSuiteOutcome.Passed => false,
        AnalyzerSuiteOutcome.TimingExceeded => retry != AnalyzerSuiteOutcome.Passed,
        _ => true,
    };

    /// <summary>Formats the gated ratio of a measurement for a log line.</summary>
    /// <param name="measurement">The measurement.</param>
    /// <param name="metric">The gate metric.</param>
    public static string FormatRatio(AnalyzerRegressionMeasurement measurement, AnalyzerTimingMetric metric) =>
        measurement.CompilerComparison.GatedRatio(metric) is { } ratio ? ratio.ToString("F3", CultureInfo.InvariantCulture) : "missing";

    private static bool HasSameMeasurementSettings(AnalyzerRegressionBaseline baseline, AnalyzerRegressionBaseline settings) =>
        baseline.Samples == settings.Samples
        && baseline.Iterations == settings.Iterations
        && baseline.ComparisonPairs == settings.ComparisonPairs
        && baseline.GateMetric == settings.GateMetric
        && baseline.MaximumCompilerOverheadRatio == settings.MaximumCompilerOverheadRatio
        && baseline.MaximumAllocationRatio == settings.MaximumAllocationRatio;
}
