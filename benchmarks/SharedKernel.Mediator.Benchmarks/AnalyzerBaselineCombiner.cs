using System.Globalization;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Combines independent baseline collections into one baseline of per-field medians.</summary>
internal static class AnalyzerBaselineCombiner
{
    /// <summary>Smallest number of collections that a combined baseline needs.</summary>
    public const int MinimumInputs = 3;

    /// <summary>Combines the collections; suites keep the order of the first collection.</summary>
    /// <param name="inputs">An odd number of mutually comparable collections, at least <see cref="MinimumInputs"/>.</param>
    public static AnalyzerBaselineCombination Combine(IReadOnlyList<AnalyzerRegressionBaseline> inputs)
    {
        if (DescribeIncomparable(inputs) is { } error)
        {
            return new AnalyzerBaselineCombination(null, error);
        }

        var first = inputs[0];
        var combined = new AnalyzerRegressionMeasurement[first.Measurements.Length];
        for (var index = 0; index < combined.Length; index++)
        {
            var suite = first.Measurements[index].Suite;
            AnalyzerRegressionMeasurement[] samples = [.. inputs.Select(input => input.Measurements.Single(item => item.Suite == suite))];
            if (DescribeUnusable(samples) is { } unusable)
            {
                return new AnalyzerBaselineCombination(null, unusable);
            }

            combined[index] = CombineSuite(samples);
        }

        return new AnalyzerBaselineCombination(first with { CombinedRuns = inputs.Count, Measurements = combined }, null);
    }

    private static string? DescribeIncomparable(IReadOnlyList<AnalyzerRegressionBaseline> inputs)
    {
        if (inputs.Count < MinimumInputs || inputs.Count % 2 == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Combine an odd number of collections, at least {MinimumInputs}; got {inputs.Count}.");
        }

        var first = inputs[0];
        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index];
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            if (input.Measurements is null || input.CombinedRuns != 1)
            {
                return "Input " + number + " is not a single collection with measurements.";
            }

            if (!AnalyzerRegressionGate.IsComparable(first, input))
            {
                return "Input " + number + " differs from input 1 in runtime, OS, architecture, tiering, schema, workload settings, gate metric or limits.";
            }

            var suites = input.Measurements.Select(static item => item.Suite).ToHashSet(StringComparer.Ordinal);
            if (suites.Count != input.Measurements.Length || suites.Count != first.Measurements.Length
                || !first.Measurements.All(item => suites.Contains(item.Suite)))
            {
                return "Input " + number + " does not hold the same suites as input 1, each once.";
            }
        }

        return null;
    }

    private static string? DescribeUnusable(AnalyzerRegressionMeasurement[] samples)
    {
        var suite = samples[0].Suite;
        if (samples.Any(sample => sample.Diagnostics != samples[0].Diagnostics))
        {
            return "The inputs report different diagnostic counts for " + suite + ".";
        }

        return samples.All(static sample => sample.CompilerComparison is
        {
            MedianPairedElapsedRatio: not null, MedianPairedCpuRatio: not null, ElapsedRatioSpread: not null, CpuRatioSpread: not null,
        })
            ? null
            : "An input lacks a paired ratio or its spread for " + suite + ".";
    }

    private static AnalyzerRegressionMeasurement CombineSuite(AnalyzerRegressionMeasurement[] samples)
    {
        AnalyzerCompilerComparison[] comparisons = [.. samples.Select(static sample => sample.CompilerComparison)];
        var comparison = new AnalyzerCompilerComparison(
            Median(comparisons, static item => item.CompilerOnlyMilliseconds),
            Median(comparisons, static item => item.CompilerAndAnalyzerMilliseconds),
            Median(comparisons, static item => item.CompilerOnlyCpuMilliseconds),
            Median(comparisons, static item => item.CompilerAndAnalyzerCpuMilliseconds),
            Median(comparisons, static item => item.MedianPairedElapsedRatio!.Value),
            Median(comparisons, static item => item.MedianPairedCpuRatio!.Value),
            CombineSpread([.. comparisons.Select(static item => item.ElapsedRatioSpread!)]),
            CombineSpread([.. comparisons.Select(static item => item.CpuRatioSpread!)]));
        return new AnalyzerRegressionMeasurement(
            samples[0].Suite,
            Median(samples, static sample => sample.Milliseconds),
            Median(samples, static sample => sample.CpuMilliseconds),
            Median(samples, static sample => sample.AnalyzerMilliseconds),
            SampleStatistics.Median(samples.Select(static sample => sample.AllocatedBytes)),
            samples[0].Diagnostics,
            comparison);
    }

    private static RatioSpread CombineSpread(RatioSpread[] spreads) => new(
        Median(spreads, static spread => spread.Minimum),
        Median(spreads, static spread => spread.Maximum),
        Median(spreads, static spread => spread.InterquartileRange));

    private static double Median<T>(T[] items, Func<T, double> field) => SampleStatistics.Median(items.Select(field));
}
