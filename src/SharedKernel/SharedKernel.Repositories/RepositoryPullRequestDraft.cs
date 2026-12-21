namespace SharedKernel.Repositories;

/// <summary>A draft pull request to open between two branches of the same repository.</summary>
/// <param name="Title">The title, without a draft marker.</param>
/// <param name="Body">The description in Markdown.</param>
/// <param name="Head">The branch with the changes, which must have been pushed.</param>
/// <param name="Base">The branch that the changes are for.</param>
public sealed record RepositoryPullRequestDraft(string Title, string Body, string Head, string Base);
