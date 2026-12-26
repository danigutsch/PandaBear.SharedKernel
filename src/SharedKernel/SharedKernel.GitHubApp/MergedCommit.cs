namespace SharedKernel.GitHubApp;

/// <summary>The merge commit that GitHub made on a branch.</summary>
/// <param name="Id">The commit id.</param>
/// <param name="TreeId">The id of the commit's tree.</param>
/// <param name="Verified">Whether GitHub reports the commit's signature as verified.</param>
public sealed record MergedCommit(string Id, string TreeId, bool Verified);
