using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>The result of running one regression workload's analyzer once.</summary>
/// <param name="Workload">The workload that ran.</param>
/// <param name="Result">The analysis result.</param>
internal sealed record WorkloadRun(AnalyzerRegressionWorkload Workload, AnalysisResult Result)
{
    /// <summary>Gets every diagnostic that the analyzer reported.</summary>
    public Diagnostic[] Diagnostics => [.. Result.GetAllDiagnostics()];
}
