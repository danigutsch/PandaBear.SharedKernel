using System.Globalization;
using System.IO.Enumeration;

namespace SharedKernel.AI.Agents;

/// <summary>Walks through the files in a directory and below.</summary>
/// <param name="workspace">The workspace.</param>
/// <param name="directory">The full path of the directory.</param>
/// <param name="most">The most files and directories to look at.</param>
/// <param name="ct">Cancels the walk.</param>
internal sealed class WorkspaceEnumerator(AgentWorkspace workspace, string directory, int most, CancellationToken ct)
    : FileSystemEnumerator<WorkspacePath>(directory, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint })
{
    private int _seen;

    /// <summary>Gets how many directories could not be read.</summary>
    internal int Unreadable { get; private set; }

    /// <inheritdoc />
    /// <exception cref="AgentToolException">There are too many files.</exception>
    protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
    {
        ct.ThrowIfCancellationRequested();
        return ++_seen > most
            ? throw new AgentToolException(string.Create(CultureInfo.InvariantCulture, $"There are more than {most} files and directories. Narrow the path."))
            : !entry.IsDirectory && !AgentWorkspace.IsGitData(entry.FileName);
    }

    /// <inheritdoc />
    protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry) =>
        !AgentWorkspace.IsGitData(entry.FileName) && !workspace.HiddenDirectories.Contains(entry.FileName.ToString());

    /// <inheritdoc />
    protected override WorkspacePath TransformEntry(ref FileSystemEntry entry)
    {
        var full = entry.ToFullPath();
        return new WorkspacePath(full, Path.GetRelativePath(workspace.Root, full).Replace(Path.DirectorySeparatorChar, '/'));
    }

    /// <inheritdoc />
    protected override bool ContinueOnError(int error)
    {
        Unreadable++;
        return true;
    }
}
