namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Builds baselines and measurements with chosen values for the gate and combiner tests.</summary>
internal static class Baselines
{
    /// <summary>The suite name that single-suite baselines use.</summary>
    public const string Suite = "StyleAnalyzer/10";

    /// <summary>Creates a measurement whose paired ratios and spreads are all <paramref name="ratio"/>.</summary>
    public static AnalyzerRegressionMeasurement Measurement(
        double ratio = 1.2,
        long allocatedBytes = 1_000,
        int diagnostics = 10,
        string suite = Suite,
        double milliseconds = 5) =>
        new(suite, milliseconds, milliseconds, milliseconds / 2, allocatedBytes, diagnostics, new AnalyzerCompilerComparison(
            milliseconds, milliseconds * ratio, milliseconds, milliseconds * ratio, ratio, ratio,
            new RatioSpread(ratio, ratio, 0), new RatioSpread(ratio, ratio, 0)));

    /// <summary>Creates a single collection with the gate's current metric and limits.</summary>
    public static AnalyzerRegressionBaseline Collection(params AnalyzerRegressionMeasurement[] measurements) => new(
        5, ".NET 11.0.0", "Ubuntu 26.04.1 LTS", "X64", "1", null, [10, 100, 500], 9, 3, 11,
        AnalyzerRegressionGate.TimingMetric,
        AnalyzerRegressionGate.MaximumCompilerOverheadRatio,
        AnalyzerRegressionGate.MaximumAllocationRatio,
        CombinedRuns: 1,
        Measurements: measurements);

    /// <summary>Returns the baseline with one comparability setting, named as the gate tests name it, changed.</summary>
    public static AnalyzerRegressionBaseline WithChangedSetting(AnalyzerRegressionBaseline baseline, string setting) => setting switch
    {
        "schema" => baseline with { SchemaVersion = 4 },
        "runtime" => baseline with { Runtime = ".NET 11.1.0" },
        "operating system" => baseline with { OperatingSystem = "Windows" },
        "architecture" => baseline with { Architecture = "Arm64" },
        "tiering" => baseline with { DotnetTieredCompilation = "0" },
        "compatibility tiering" => baseline with { ComPlusTieredCompilation = "0" },
        "source counts" => baseline with { SourceCounts = [10, 100] },
        "samples" => baseline with { Samples = 5 },
        "iterations" => baseline with { Iterations = 5 },
        "pairs" => baseline with { ComparisonPairs = 5 },
        "gate metric" => baseline with { GateMetric = AnalyzerTimingMetric.PairedElapsedRatio },
        "overhead limit" => baseline with { MaximumCompilerOverheadRatio = 2 },
        "allocation limit" => baseline with { MaximumAllocationRatio = 2 },
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Unknown setting."),
    };
}
