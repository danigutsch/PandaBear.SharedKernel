namespace SharedKernel.CI;

/// <summary>Names source files that a test project covers although its name does not say so.</summary>
/// <param name="Tests">A pattern for the name of the test project, such as <c>SharedKernel.Repository.Tests</c>.</param>
/// <param name="Covers">Path patterns of the source files that the test project covers.</param>
public sealed record CoverageOwner(string Tests, IReadOnlyList<string> Covers);
