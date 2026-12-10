namespace SharedKernel.Mediator.Benchmarks;

/// <summary>The result of combining independent baseline collections.</summary>
/// <param name="Baseline">The combined baseline, or null when the inputs cannot be combined.</param>
/// <param name="Error">Why the inputs cannot be combined, or null.</param>
internal sealed record AnalyzerBaselineCombination(AnalyzerRegressionBaseline? Baseline, string? Error);
