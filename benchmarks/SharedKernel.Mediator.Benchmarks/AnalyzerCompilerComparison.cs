namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Paired compiler measurements for one analyzer and synthetic workload.</summary>
/// <param name="CompilerOnlyMilliseconds">Median elapsed compiler time without diagnostic analyzers.</param>
/// <param name="CompilerAndAnalyzerMilliseconds">Median elapsed compiler and analyzer time.</param>
/// <param name="CompilerOnlyCpuMilliseconds">Median process CPU time of the compiler without diagnostic analyzers.</param>
/// <param name="CompilerAndAnalyzerCpuMilliseconds">Median process CPU time of the compiler and analyzer.</param>
/// <param name="MedianPairedElapsedRatio">Median of individual compiler-plus-analyzer to compiler-only elapsed time ratios.</param>
/// <param name="MedianPairedCpuRatio">Median of individual compiler-plus-analyzer to compiler-only process CPU time ratios.</param>
/// <param name="ElapsedRatioSpread">Dispersion of the individual elapsed time ratios.</param>
/// <param name="CpuRatioSpread">Dispersion of the individual process CPU time ratios.</param>
internal sealed record AnalyzerCompilerComparison(
    double CompilerOnlyMilliseconds,
    double CompilerAndAnalyzerMilliseconds,
    double CompilerOnlyCpuMilliseconds,
    double CompilerAndAnalyzerCpuMilliseconds,
    double? MedianPairedElapsedRatio,
    double? MedianPairedCpuRatio,
    RatioSpread? ElapsedRatioSpread,
    RatioSpread? CpuRatioSpread)
{
    /// <summary>Summarizes the samples of both arms; the two lists hold one sample per pair, in pair order.</summary>
    /// <param name="compilerOnly">The samples of the compiler-only arm.</param>
    /// <param name="compilerAndAnalyzer">The samples of the compiler-and-analyzer arm.</param>
    /// <exception cref="ArgumentException">An arm is empty or the arms have different counts.</exception>
    public static AnalyzerCompilerComparison FromPairs(IReadOnlyList<ArmSample> compilerOnly, IReadOnlyList<ArmSample> compilerAndAnalyzer)
    {
        double[] controlElapsed = [.. compilerOnly.Select(static sample => sample.ElapsedMilliseconds)];
        double[] treatmentElapsed = [.. compilerAndAnalyzer.Select(static sample => sample.ElapsedMilliseconds)];
        double[] controlCpu = [.. compilerOnly.Select(static sample => sample.CpuMilliseconds)];
        double[] treatmentCpu = [.. compilerAndAnalyzer.Select(static sample => sample.CpuMilliseconds)];
        var elapsedRatios = SampleStatistics.PairedRatios(treatmentElapsed, controlElapsed);
        var cpuRatios = SampleStatistics.PairedRatios(treatmentCpu, controlCpu);
        return new AnalyzerCompilerComparison(
            SampleStatistics.Median(controlElapsed),
            SampleStatistics.Median(treatmentElapsed),
            SampleStatistics.Median(controlCpu),
            SampleStatistics.Median(treatmentCpu),
            elapsedRatios.Length == 0 ? null : SampleStatistics.Median(elapsedRatios),
            cpuRatios.Length == 0 ? null : SampleStatistics.Median(cpuRatios),
            elapsedRatios.Length == 0 ? null : SampleStatistics.Spread(elapsedRatios),
            cpuRatios.Length == 0 ? null : SampleStatistics.Spread(cpuRatios));
    }

    /// <summary>Returns the median paired ratio that the given gate metric names.</summary>
    /// <param name="metric">The gate metric.</param>
    public double? GatedRatio(AnalyzerTimingMetric metric) =>
        metric == AnalyzerTimingMetric.PairedCpuRatio ? MedianPairedCpuRatio : MedianPairedElapsedRatio;
}
