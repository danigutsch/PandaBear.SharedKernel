namespace SharedKernel.Repositories;

/// <summary>What a forge answers for an issue number. Forges number issues and pull requests together, so the number can belong to either.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="IsOpen">Whether it is open.</param>
/// <param name="IsPullRequest">Whether the number belongs to a pull request.</param>
/// <param name="Labels">The names of its labels.</param>
public sealed record ReferencedIssue(long Number, bool IsOpen, bool IsPullRequest, IReadOnlyList<string> Labels)
{
    /// <summary>Returns whether it has a label. Forges match label names ignoring case.</summary>
    /// <param name="label">The label name.</param>
    /// <returns><see langword="true"/> when it has the label.</returns>
    public bool HasLabel(string label) => Labels.Contains(label, StringComparer.OrdinalIgnoreCase);
}
