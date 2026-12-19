namespace SharedKernel.Repositories;

/// <summary>The difference between two commits as text.</summary>
/// <param name="Text">The unified diff. Bytes that are not UTF-8 are replaced.</param>
/// <param name="IsShortened">Whether the end is missing because the diff is longer than the limit.</param>
public sealed record GitDiff(string Text, bool IsShortened);
