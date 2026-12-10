namespace SharedKernel.Mediator.Benchmarks;

/// <summary>The outcome of comparing one measurement with its baseline, and the reason when it did not pass.</summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="Reason">What is outside its band; empty when the measurement passed.</param>
internal sealed record AnalyzerSuiteVerdict(AnalyzerSuiteOutcome Outcome, string Reason);
