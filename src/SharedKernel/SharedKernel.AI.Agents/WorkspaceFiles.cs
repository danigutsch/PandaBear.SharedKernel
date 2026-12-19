namespace SharedKernel.AI.Agents;

/// <summary>The files in a directory and below, without links, hidden directories and the data of Git.</summary>
/// <param name="Files">The files, sorted by path.</param>
/// <param name="Unreadable">How many directories could not be read. A command can make directories that nobody can open.</param>
internal sealed record WorkspaceFiles(IReadOnlyList<WorkspacePath> Files, int Unreadable)
{
    /// <summary>The most files and directories to look at. A command can create millions, and all of their paths would be in memory.</summary>
    internal const int Most = 200_000;

    /// <summary>Finds the files.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="directory">The full path of the directory.</param>
    /// <param name="most">The most files and directories to look at.</param>
    /// <param name="ct">Cancels the search.</param>
    /// <returns>The files.</returns>
    /// <exception cref="AgentToolException">There are too many.</exception>
    internal static WorkspaceFiles In(AgentWorkspace workspace, string directory, int most, CancellationToken ct)
    {
        using var files = new WorkspaceEnumerator(workspace, directory, most, ct);
        var found = new List<WorkspacePath>();
        while (files.MoveNext())
        {
            found.Add(files.Current);
        }

        return new WorkspaceFiles([.. found.OrderBy(static file => file.Relative, StringComparer.Ordinal)], files.Unreadable);
    }
}
