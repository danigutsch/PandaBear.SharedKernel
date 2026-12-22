namespace SharedKernel.AI.Agents;

/// <summary>Reads the <c>AGENTS.md</c> files of a repository.</summary>
public static class AgentInstructions
{
    private const string FileName = "AGENTS.md";
    private const int MostCharacters = 64 * 1024;

    /// <summary>Returns the content of every <c>AGENTS.md</c> in a directory and below, from the root down, each with the directory it applies to.</summary>
    /// <param name="directory">The repository. Use a checkout that the agent cannot change, or it could rewrite its own rules.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instructions, or an empty text when there are none. A file that does not fit into 65,536 characters with those before it is only named.</returns>
    /// <exception cref="AgentToolException">A file cannot be read.</exception>
    public static async Task<string> Read(string directory, CancellationToken cancellationToken)
    {
        var workspace = new AgentWorkspace(directory);
        var files = WorkspaceFiles.In(workspace, workspace.Root, WorkspaceFiles.Most, cancellationToken).Files.Where(static file => Path.GetFileName(file.Relative) == FileName).OrderBy(static file => file.Relative.Count(static character => character == '/'));
        var sections = new List<string>();
        var left = MostCharacters;
        foreach (var file in files)
        {
            var content = await TextFile.Read(file, cancellationToken).ConfigureAwait(false);
            var text = content.Text.Trim();
            if (text.Length > left)
            {
                text = "This file is too long to include. Read it before you change files it applies to.";
            }

            left -= text.Length;
            var scope = file.Relative == FileName ? "all files" : $"files below {file.Relative[..^FileName.Length]}";
            sections.Add($"# {file.Relative} (applies to {scope})\n\n{text}");
        }

        return string.Join("\n\n", sections);
    }
}
