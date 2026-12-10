namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Decides which symbolic links a restored Radicale tree may hold. The configuration lane links the shared collection into every home, and a restore keeps a link as a link, so a site
/// names that link and the walk accepts it, without ever following it, only when it is relative and stays inside the restored root. Every other link is a failure.
/// </summary>
/// <param name="Names">The file names that are accepted as links.</param>
/// <param name="Root">The full path of the restored root.</param>
internal sealed record RadicaleLinkPolicy(IReadOnlySet<string> Names, string Root)
{
    /// <summary>Returns whether a link is declared and its target is relative and inside the root.</summary>
    /// <param name="link">The link found in the tree.</param>
    internal bool Allows(FileSystemInfo link)
    {
        if (!Names.Contains(link.Name) || link.LinkTarget is not { } target || Path.IsPathRooted(target))
        {
            return false;
        }

        var resolved = Path.GetFullPath(Path.Join(Path.GetDirectoryName(link.FullName), target));
        return resolved.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
