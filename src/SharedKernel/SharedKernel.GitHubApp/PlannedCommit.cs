namespace SharedKernel.GitHubApp;

/// <summary>A local commit that <see cref="BranchPublisher"/> can replay.</summary>
/// <param name="Id">The local commit id.</param>
/// <param name="Headline">The first line of the message.</param>
/// <param name="Body">The rest of the message, or <see langword="null"/> for none.</param>
/// <param name="Changes">The files the commit changes. A rename is a removal plus an addition.</param>
public sealed record PlannedCommit(string Id, string Headline, string? Body, IReadOnlyList<FileChange> Changes)
{
    /// <summary>The directory whose files GitHub lets a token change only with the <c>workflows</c> permission.</summary>
    public const string WorkflowDirectory = ".github/workflows/";

    /// <summary>
    /// Gets the Git object id of the commit's whole tree, or <see langword="null"/> when the caller has none. With an id, a commit
    /// that is made with file modes must have the same tree on GitHub, or the branch does not move to it.
    /// </summary>
    public string? TreeId { get; init; }

    /// <summary>Gets whether the commit adds, changes, or removes a file under <see cref="WorkflowDirectory"/>, which the token may do only with the <c>workflows</c> permission.</summary>
    public bool ChangesWorkflows => Changes.Any(static change => change.Path.StartsWith(WorkflowDirectory, StringComparison.Ordinal));
}
