namespace SharedKernel.GitHubApp;

/// <summary>A local commit and the commit that GitHub created from it.</summary>
/// <param name="LocalId">The local commit id.</param>
/// <param name="RemoteId">The id of the commit that GitHub created, signed by GitHub.</param>
public sealed record PublishedCommit(string LocalId, string RemoteId);
