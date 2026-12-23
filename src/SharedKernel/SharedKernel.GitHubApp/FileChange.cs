namespace SharedKernel.GitHubApp;

/// <summary>One file that a commit adds, changes, or removes.</summary>
/// <param name="Path">The repository-relative path, with <c>/</c> separators.</param>
/// <param name="BlobId">The Git object id of the new content, or <see langword="null"/> when the commit removes the file.</param>
public sealed record FileChange(string Path, string? BlobId)
{
    /// <summary>Gets whether the commit removes the file.</summary>
    public bool IsDeletion => BlobId is null;
}
