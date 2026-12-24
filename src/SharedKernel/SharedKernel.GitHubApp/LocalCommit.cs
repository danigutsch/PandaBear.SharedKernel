namespace SharedKernel.GitHubApp;

/// <summary>A local commit that <see cref="BranchCommitAdder"/> can add to a remote branch.</summary>
/// <param name="Id">The local commit id.</param>
/// <param name="Headline">The first line of the message.</param>
/// <param name="Paths">The repository-relative paths that the commit changes, with <c>/</c> separators. A rename names both paths.</param>
public sealed record LocalCommit(string Id, string Headline, IReadOnlyList<string> Paths);
