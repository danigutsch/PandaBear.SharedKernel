namespace SharedKernel.GitHubApp;

/// <summary>A local commit that can be replayed through <c>createCommitOnBranch</c>.</summary>
/// <param name="Id">The local commit id.</param>
/// <param name="Headline">The first line of the message.</param>
/// <param name="Body">The rest of the message, or <see langword="null"/> for none.</param>
/// <param name="Changes">The files the commit changes. A rename is a removal plus an addition.</param>
public sealed record PlannedCommit(string Id, string Headline, string? Body, IReadOnlyList<FileChange> Changes)
{
    /// <summary>The directory whose files GitHub lets a token change only with the <c>workflows</c> permission.</summary>
    public const string WorkflowDirectory = ".github/workflows/";

    /// <summary>Gets whether the commit adds, changes, or removes a file under <see cref="WorkflowDirectory"/>, which the token may do only with the <c>workflows</c> permission.</summary>
    public bool ChangesWorkflows => Changes.Any(static change => change.Path.StartsWith(WorkflowDirectory, StringComparison.Ordinal));
}
