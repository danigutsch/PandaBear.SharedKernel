namespace SharedKernel.Repositories;

/// <summary>Finds the names that kept files had before they moved, because a path filter knows only the names it is given.</summary>
internal static class EarlierFileNames
{
    /// <summary>
    /// Walks the history of <c>HEAD</c> from the newest commit to the oldest. An earlier name that another file has now, or had
    /// at any other time, is returned apart, because keeping the name would keep that file too.
    /// </summary>
    public static async Task<(IReadOnlyList<string> Earlier, IReadOnlyList<string> Reused)> Find(
        ExtractionGit git, string root, IReadOnlyList<string> paths, IEnumerable<string> tracked, CancellationToken ct)
    {
        var log = await git.Run(
            root, ["log", "-z", "--format=", "--name-status", "--diff-filter=ADR", "--find-renames", "-l5000", "--topo-order", "HEAD"], ct).ConfigureAwait(false);
        var fields = log.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var earlier = new SortedSet<string>(StringComparer.Ordinal);
        var reused = new SortedSet<string>(StringComparer.Ordinal);
        var ended = new HashSet<string>(StringComparer.Ordinal);
        var left = new HashSet<string>(StringComparer.Ordinal);
        var taken = tracked.ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < fields.Length;)
        {
            var change = fields[index].Trim();
            if (change is "A" or "D")
            {
                // WHY: A deletion before the move ended the life of another file with the same name.
                (change == "A" ? taken : ended).Add(fields[index + 1]);
                index += 2;
                continue;
            }

            var (from, to) = (fields[index + 1], fields[index + 2]);
            index += 3;
            if (!paths.Any(path => Holds(path, from)) && (earlier.Contains(to) || paths.Any(path => Holds(path, to))))
            {
                (taken.Contains(from) ? reused : earlier).Add(from);
            }

            // WHY: A second move away from a name, in an older commit, was the move of another file.
            if (!left.Add(from))
            {
                ended.Add(from);
            }

            taken.Add(to);
        }

        reused.UnionWith(earlier.Where(ended.Contains));
        earlier.ExceptWith(reused);
        return ([.. earlier], [.. reused]);
    }

    /// <summary>Returns whether <paramref name="path"/>, a file or a directory that ends in <c>/</c>, is or holds <paramref name="file"/>.</summary>
    public static bool Holds(string path, string file) =>
        path is [.., '/'] ? file.StartsWith(path, StringComparison.Ordinal) : string.Equals(file, path, StringComparison.Ordinal);
}
