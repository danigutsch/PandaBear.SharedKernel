namespace SharedKernel.Repositories;

/// <summary>A file that differs between two commits. A renamed file is a deleted and an added one.</summary>
/// <param name="Path">The path relative to the repository root, with <c>/</c> separators.</param>
/// <param name="Kind">What happened to it.</param>
public sealed record GitChange(string Path, GitChangeKind Kind);
