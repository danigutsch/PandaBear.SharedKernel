namespace SharedKernel.Inventory.Tool;

/// <summary>A merge that landed while at least one required status context was not yet green.</summary>
/// <param name="Repository">The <c>owner/name</c> of the repository.</param>
/// <param name="Pull">The pull request number.</param>
/// <param name="MergedAt">When the merge happened.</param>
/// <param name="NotGreen">The required contexts that were not green at the merge, in ordinal order.</param>
/// <param name="GreenAt">For each such context, when it first succeeded, or <see langword="null"/> when it never did.</param>
/// <param name="Acknowledged">Whether the declaration lists the merge as a known override.</param>
/// <param name="Reason">The reason the declaration gives for a known override; empty for a merge that no declaration excuses.</param>
internal sealed record ForgejoMergeOverride(string Repository, long Pull, DateTimeOffset MergedAt, IReadOnlyList<string> NotGreen,
    IReadOnlyDictionary<string, DateTimeOffset?> GreenAt, bool Acknowledged, string Reason);
