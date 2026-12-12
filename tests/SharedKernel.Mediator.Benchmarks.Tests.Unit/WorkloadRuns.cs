using Microsoft.CodeAnalysis;

namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Creates and runs regression workloads at small source counts for the workload tests.</summary>
internal static class WorkloadRuns
{
    /// <summary>The source count of the smaller workload.</summary>
    public const int SmallCount = 2;

    /// <summary>The source count of the larger workload, which must report more diagnostics.</summary>
    public const int LargerCount = 4;

    /// <summary>The analyzer type name of each workload.</summary>
    public static TheoryData<string> Analyzers() =>
        [.. AnalyzerRegressionWorkloads.Create(SmallCount).Select(static workload => workload.Analyzer.GetType().Name)];

    /// <summary>Returns the workload of the named analyzer at a source count.</summary>
    public static AnalyzerRegressionWorkload Workload(int sourceCount, string analyzer) =>
        AnalyzerRegressionWorkloads.Create(sourceCount).Single(workload => workload.Analyzer.GetType().Name == analyzer);

    /// <summary>Runs the workload's analyzer once and returns every diagnostic it reported, failing when the analyzer did not run.</summary>
    public static async Task<Diagnostic[]> Diagnostics(AnalyzerRegressionWorkload workload)
    {
        var result = await workload.Analyze(workload.CreateCompilation());
        result.AnalyzerTelemetryInfo.Keys.ShouldContain(workload.Analyzer);
        return [.. result.GetAllDiagnostics()];
    }
}
