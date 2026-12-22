namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Assertions on the verdict that the analyzer regression gate gives one suite.</summary>
internal static class AnalyzerSuiteVerdictShouldExtensions
{
    /// <summary>Asserts that the verdict is a failure, which no retry can clear, with exactly the reason.</summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="reason">The expected reason.</param>
    public static void ShouldFail(this AnalyzerSuiteVerdict verdict, string reason) =>
        verdict.ShouldBe(new AnalyzerSuiteVerdict(AnalyzerSuiteOutcome.Failed, reason));
}
