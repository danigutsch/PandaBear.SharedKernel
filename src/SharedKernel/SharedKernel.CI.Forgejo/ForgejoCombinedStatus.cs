namespace SharedKernel.CI.Forgejo;

/// <summary>One page of the combined status of a commit.</summary>
/// <param name="Statuses">The latest status of each context, or <see langword="null"/> for a commit without statuses and after the last page.</param>
internal sealed record ForgejoCombinedStatus(ForgejoCommitStatus?[]? Statuses);
