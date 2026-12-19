namespace SharedKernel.Repositories;

/// <summary>A commit of the files in a directory.</summary>
/// <param name="Commit">The commit, which is the parent when nothing changed.</param>
/// <param name="PutBack">The changed files that had to stay as they were. The commit and the directory have them as in the parent.</param>
public sealed record GitCommitResult(string Commit, IReadOnlyList<string> PutBack);
