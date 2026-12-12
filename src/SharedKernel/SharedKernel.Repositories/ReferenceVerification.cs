namespace SharedKernel.Repositories;

/// <summary>The outcome of <see cref="ReferenceVerifier.Verify(string, CancellationToken)"/>.</summary>
/// <param name="FileCount">How many tracked text files were scanned.</param>
/// <param name="Issues">The issue and pull request references in path and line order, then the exclusions that match no file.</param>
public sealed record ReferenceVerification(int FileCount, IReadOnlyList<VerificationIssue> Issues);
