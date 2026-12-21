namespace SharedKernel.Repositories;

/// <summary>An issue of a repository on a forge.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The body in Markdown, or an empty string. Anyone who can open an issue can write it.</param>
/// <param name="Author">The account that opened it, or an empty string when the forge no longer names one.</param>
/// <param name="Labels">The names of its labels.</param>
/// <param name="IsOpen">Whether it is open.</param>
/// <param name="Address">The address of its page.</param>
public sealed record RepositoryIssue(long Number, string Title, string Body, string Author, IReadOnlyList<string> Labels, bool IsOpen, Uri Address)
{
    /// <summary>Returns whether the issue has a label. Forges match label names ignoring case.</summary>
    /// <param name="label">The label name.</param>
    /// <returns><see langword="true"/> when it has the label.</returns>
    public bool HasLabel(string label) => Labels.Contains(label, StringComparer.OrdinalIgnoreCase);
}
