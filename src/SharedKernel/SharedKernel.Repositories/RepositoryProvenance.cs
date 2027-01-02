namespace SharedKernel.Repositories;

/// <summary>Where the history of an extracted repository came from.</summary>
/// <param name="Cluster">The part of the source repository that was extracted.</param>
/// <param name="SourceRepository">The source repository as <c>owner/name</c>.</param>
/// <param name="SourceRevision">The commit of the source repository.</param>
/// <param name="FilteredRevision">The commit that <paramref name="SourceRevision"/> became.</param>
/// <param name="PathsSha256">The SHA-256 hash of the list of kept paths, as lowercase hexadecimal characters.</param>
/// <param name="FilterRepoVersion">What <c>git filter-repo --version</c> printed.</param>
public sealed record RepositoryProvenance(
    string Cluster, string SourceRepository, string SourceRevision, string FilteredRevision, string PathsSha256, string FilterRepoVersion);
