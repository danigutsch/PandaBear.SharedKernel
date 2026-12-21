using SharedKernel.IO;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>The directory whose files an agent reads and changes. Links are never followed, and nothing outside of it can be reached.</summary>
/// <param name="root">The absolute path of the directory.</param>
public sealed class AgentWorkspace(string root)
{
    /// <summary>Gets the absolute path of the directory.</summary>
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    /// <summary>
    /// Gets whether the file tools may change a file, by its path relative to the root with <c>/</c> separators. Commands do not ask it, so check
    /// the changes afterwards too.
    /// </summary>
    public Func<string, bool> CanChange { get; init; } = static _ => true;

    /// <summary>
    /// Gets the names of directories that are left out of lists and searches. Their files can still be read by path. The data of Git is never
    /// available, whether it is named here or not.
    /// </summary>
    public IReadOnlyCollection<string> HiddenDirectories { get; init; } = [".git", "bin", "node_modules", "obj"];

    /// <summary>Finds a file or directory.</summary>
    /// <param name="path">The path as the model wrote it: relative to the root, or as commands in the sandbox see it.</param>
    /// <returns>The full path, and the one relative to the root.</returns>
    /// <exception cref="AgentToolException">It is outside of the workspace, leads through a link, or belongs to Git.</exception>
    internal WorkspacePath Find(string path)
    {
        var relative = path.StartsWith(SandboxCommand.WorkspacePath + "/", StringComparison.Ordinal) ? path[(SandboxCommand.WorkspacePath.Length + 1)..] : path;
        relative = relative.StartsWith("./", StringComparison.Ordinal) ? relative[2..] : relative;
        relative = relative.EndsWith('/', StringComparison.Ordinal) ? relative[..^1] : relative;
        if (!RepositoryPath.TryParse(relative, out var parsed) || relative.Contains('\0', StringComparison.Ordinal))
        {
            throw new AgentToolException($"'{path}' is not a path in the workspace. Use one such as src/File.cs.");
        }

        if (relative.Split('/').Any(static name => IsGitData(name)))
        {
            throw new AgentToolException("The data of Git is not available.");
        }

        try
        {
            return new WorkspacePath(parsed.ResolveUnder(Root), relative);
        }
        catch (InvalidOperationException exception)
        {
            throw new AgentToolException($"'{relative}' leads through a link, which is not followed.", exception);
        }
    }

    /// <summary>Finds a directory.</summary>
    /// <param name="path">The path as the model wrote it, where <c>.</c> is the root.</param>
    /// <returns>The full path.</returns>
    /// <exception cref="AgentToolException">There is no such directory, or it is not available.</exception>
    internal string FindDirectory(string path)
    {
        if (path is "" or "." or "./" or SandboxCommand.WorkspacePath or SandboxCommand.WorkspacePath + "/")
        {
            return Root;
        }

        var found = Find(path);
        return Directory.Exists(found.Full) ? found.Full : throw new AgentToolException($"There is no directory '{found.Relative}'.");
    }

    /// <summary>Returns whether a name belongs to Git. In a second worktree it is a file that has a path on this machine.</summary>
    /// <param name="name">The name of a file or directory.</param>
    /// <returns><see langword="true"/> when no tool may show it.</returns>
    internal static bool IsGitData(ReadOnlySpan<char> name) => name.Equals(".git", StringComparison.OrdinalIgnoreCase);
}
