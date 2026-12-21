using System.IO.Enumeration;

namespace SharedKernel.Repositories;

/// <summary>Finds the documentation files that <c>verify-links</c> scans.</summary>
internal static class DocumentationFiles
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static readonly EnumerationOptions DirectoryEntries = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
    };

    /// <summary>
    /// Selects the files that the paths name, or that the include patterns match when no path is given, without the excluded ones. A
    /// path or pattern that selects nothing inside the root is an issue, because a check of no files would pass.
    /// </summary>
    /// <param name="root">The resolved repository root.</param>
    /// <param name="configuration">The include and exclude patterns.</param>
    /// <param name="paths">The requested paths, or none.</param>
    /// <returns>The resolved files by root-relative path in path order, and an issue for each path or pattern that selects nothing.</returns>
    public static (IReadOnlyList<(string Relative, string Path)> Files, List<VerificationIssue> Issues) Select(
        string root,
        LinkConfiguration configuration,
        IReadOnlyList<string> paths)
    {
        Dictionary<string, string> candidates = new(PathComparer);
        List<VerificationIssue> issues = [];
        foreach (var path in paths)
        {
            if (!Add(candidates, root, Requested(root, path)))
            {
                issues.Add(new VerificationIssue(path, "names no documentation file."));
            }
        }

        foreach (var pattern in paths.Count > 0 ? [] : configuration.Include)
        {
            if (!Add(candidates, root, Included(root, pattern)))
            {
                issues.Add(new VerificationIssue(ConsumerConfigurationFile.RelativePath, $"$.links.include pattern '{pattern}' matches no file."));
            }
        }

        var files = candidates
            .Where(file => !configuration.Exclude.Any(pattern => Matches(pattern, file.Key)))
            .OrderBy(file => file.Key, StringComparer.Ordinal)
            .Select(file => (file.Key, file.Value))
            .ToArray();
        return (files, issues);
    }

    /// <summary>Returns the root-relative path with <c>/</c> separators, or <see langword="null"/> for a path outside the root.</summary>
    public static string? Relative(string root, string path)
    {
        if (string.Equals(path, root, PathComparison))
        {
            return ".";
        }

        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathComparison) ? path[prefix.Length..].Replace('\\', '/') : null;
    }

    private static bool Add(Dictionary<string, string> candidates, string root, IEnumerable<string> selected)
    {
        var any = false;
        foreach (var path in selected.Select(RealPath.Resolve))
        {
            if (Relative(root, path) is { } relative)
            {
                candidates[relative] = path;
                any = true;
            }
        }

        return any;
    }

    private static IEnumerable<string> Requested(string root, string requested)
    {
        // WHY: Symbolic links resolve before '..' applies, so the path is not normalized first.
        var path = RealPath.Resolve(Path.Combine(root, requested));
        if (Directory.Exists(path))
        {
            return Walk(path, static entry => entry.Name.EndsWith(".md", StringComparison.Ordinal));
        }

        // WHY: a missing documentation file stays selected, so the scan reports that it cannot be read.
        return MarkdownLinkRules.Lower(MarkdownLinkRules.Suffix(path)) is ".md" or ".txt" ? [path] : [];
    }

    private static IEnumerable<string> Included(string root, string pattern)
    {
        var wildcard = pattern.IndexOfAny(['*', '?']);
        if (wildcard < 0)
        {
            var path = Path.Combine(root, pattern);
            return File.Exists(path) || Directory.Exists(path) ? [path] : [];
        }

        // WHY: only the directory before the first wildcard can hold a match.
        var directory = pattern.LastIndexOf('/', wildcard, StringComparison.Ordinal);
        var start = directory < 0 ? root : Path.Combine(root, pattern[..directory]);
        return Directory.Exists(start)
            ? Walk(start, entry => Matches(pattern, Path.GetRelativePath(root, entry.FullName).Replace('\\', '/')))
            : [];
    }

    // Like Python's Path.rglob, the walk lists every entry, but it does not descend into symbolic links to directories.
    private static IEnumerable<string> Walk(string directory, Func<FileSystemInfo, bool> matches)
    {
        Stack<DirectoryInfo> pending = new([new DirectoryInfo(directory)]);
        while (pending.TryPop(out var current))
        {
            foreach (var entry in current.EnumerateFileSystemInfos("*", DirectoryEntries))
            {
                if (matches(entry))
                {
                    yield return entry.FullName;
                }

                if (entry is DirectoryInfo subdirectory && entry.LinkTarget is null)
                {
                    pending.Push(subdirectory);
                }
            }
        }
    }

    private static bool Matches(string pattern, string path) =>
        FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false);
}
