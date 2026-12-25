namespace SharedKernel.CI;

/// <summary>A mutant that needs no killing.</summary>
/// <param name="File">The repository-relative source file.</param>
/// <param name="Mutator">The Stryker mutator name, such as <c>String mutation</c>.</param>
/// <param name="Original">The source text that the mutant replaces.</param>
/// <param name="Replacement">The text that the mutant puts there.</param>
/// <param name="Reason">Why no test can or should kill it.</param>
internal sealed record MutationExemption(string File, string Mutator, string Original, string Replacement, string Reason);
