namespace SharedKernel.Forge;

/// <summary>A pull request to open.</summary>
/// <param name="Title">The title.</param>
/// <param name="Body">The description.</param>
/// <param name="Head">The branch with the changes.</param>
/// <param name="Base">The branch that the changes are for.</param>
public sealed record NewPullRequest(string Title, string Body, string Head, string Base);
