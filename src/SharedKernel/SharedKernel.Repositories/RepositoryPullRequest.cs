namespace SharedKernel.Repositories;

/// <summary>A pull request of a repository on a forge.</summary>
/// <param name="Number">The number that the forge shows.</param>
/// <param name="Title">The title.</param>
/// <param name="Head">The branch with the changes.</param>
/// <param name="Base">The branch that the changes are for.</param>
/// <param name="IsDraft">Whether it is a draft, so it cannot be merged yet.</param>
/// <param name="Address">The address of its page.</param>
public sealed record RepositoryPullRequest(long Number, string Title, string Head, string Base, bool IsDraft, Uri Address);
