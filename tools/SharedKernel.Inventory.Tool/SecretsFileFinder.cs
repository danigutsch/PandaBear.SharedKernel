namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Finds the sops stores of a site by walking the declared roots. A store is found whether or not version control tracks it, because a half-finished
/// re-key leaves files on the operator's machine that the forge never sees. A symbolic link is never followed and never skipped silently: what is behind it is not checked.
/// </summary>
internal static class SecretsFileFinder
{
    /// <summary>Searches the declared roots.</summary>
    /// <param name="directory">The directory of the declaration, which every relative path is resolved under.</param>
    /// <param name="section">The declared search.</param>
    internal static SecretsFileSet Find(string directory, SecretsFilesSection section)
    {
        var files = new SortedSet<string>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (root, required) in section.Roots.Select(static root => (root, true)).Concat(section.OptionalRoots.Select(static root => (root, false))))
        {
            var start = new DirectoryInfo(root == "." ? directory : Path.Join(directory, root));
            if (!start.Exists)
            {
                if (required)
                {
                    problems.Add($"{root}: the declared root does not exist");
                }
            }
            else if (start.LinkTarget is not null)
            {
                problems.Add($"{root}: the declared root is a symbolic link, which is not followed");
            }
            else
            {
                Walk(directory, start, section, files, problems);
            }
        }

        return new([.. files], problems);
    }

    private static void Walk(string directory, DirectoryInfo start, SecretsFilesSection section, SortedSet<string> files, List<string> problems)
    {
        var pending = new Stack<DirectoryInfo>([start]);
        while (pending.TryPop(out var current))
        {
            try
            {
                foreach (var entry in current.EnumerateFileSystemInfos())
                {
                    var relative = Path.GetRelativePath(directory, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                    if (entry is DirectoryInfo child)
                    {
                        Enter(child, relative, section, pending, problems);
                    }
                    else if (section.Suffixes.Any(suffix => entry.Name.EndsWith(suffix, StringComparison.Ordinal)) && !section.Exclude.Contains(relative))
                    {
                        Add(entry, relative, files, problems);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetRelativePath(directory, current.FullName).Replace(Path.DirectorySeparatorChar, '/')}: the directory cannot be read");
            }
        }
    }

    private static void Enter(DirectoryInfo child, string relative, SecretsFilesSection section, Stack<DirectoryInfo> pending, List<string> problems)
    {
        if (section.Skip.Contains(child.Name, StringComparer.Ordinal))
        {
            return;
        }

        if (child.LinkTarget is not null)
        {
            problems.Add($"{relative}: a symbolic link to a directory is not followed, so what is behind it is not checked (declare it under skip to accept that)");
            return;
        }

        pending.Push(child);
    }

    private static void Add(FileSystemInfo entry, string relative, SortedSet<string> files, List<string> problems)
    {
        if (entry.LinkTarget is not null)
        {
            problems.Add($"{relative}: a symbolic link is not followed, so the store behind it is not checked");
            return;
        }

        files.Add(relative);
    }
}
