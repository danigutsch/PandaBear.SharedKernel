namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Assertions on a <see cref="WorkloadRun"/>.</summary>
internal static class WorkloadRunShouldExtensions
{
    /// <summary>Asserts that the workload's analyzer ran, so an empty diagnostic list means the analyzer found nothing.</summary>
    /// <param name="run">The run.</param>
    public static void ShouldHaveRunItsAnalyzer(this WorkloadRun run) =>
        run.Result.AnalyzerTelemetryInfo.Keys.ShouldContain(run.Workload.Analyzer);
}
