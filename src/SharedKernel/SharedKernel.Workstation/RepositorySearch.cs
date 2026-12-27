using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Finds the Git repositories below a directory of the home directory. A hidden directory, a symbolic link, and a worktree, whose <c>.git</c> is
/// a file, do not count.
/// </summary>
/// <param name="Below">The directory below the home directory.</param>
/// <param name="Depth">How many levels are searched.</param>
/// <param name="Except">The names of directories that are left out with everything in them.</param>
/// <param name="Entries">The paths in each repository that are returned, or <see langword="null"/> for the repository itself.</param>
/// <param name="Existing">Whether a path that does not exist is left out.</param>
internal sealed record RepositorySearch(string Below, int Depth = 1, string[]? Except = null, string[]? Entries = null, bool Existing = false)
{
    /// <summary>The most levels that can be searched.</summary>
    public const int MaxDepth = 5;

    /// <summary>Gets whether no path can leave its directory and the depth is in its range.</summary>
    public bool IsValid => DeclarationRules.IsRelativePath(Below) && Depth is >= 1 and <= MaxDepth && (Entries ?? []).All(DeclarationRules.IsRelativePath);

    /// <summary>Returns the absolute paths, each directory before the ones in it.</summary>
    /// <param name="home">The home directory.</param>
    /// <exception cref="InvalidOperationException">The directory is reached through a symbolic link.</exception>
    /// <exception cref="IOException">A directory cannot be read.</exception>
    public IEnumerable<string> Find(string home) =>
        Repositories(RepositoryPath.Parse(Below).ResolveUnder(home), Depth)
            .SelectMany(repository => Entries is null ? [repository] : Entries.Select(entry => RepositoryPath.Parse(entry).ResolveUnder(repository)))
            .Select(Path.GetFullPath)
            .Where(path => !Existing || Path.Exists(path));

    private static bool IsRepository(string path) => new DirectoryInfo(Path.Join(path, ".git")) is { Exists: true, LinkTarget: null };

    private IEnumerable<string> Repositories(string directory, int depth)
    {
        if (depth == 0 || !Directory.Exists(directory))
        {
            return [];
        }

        return Directory.EnumerateDirectories(directory)
            .Where(path => Path.GetFileName(path) is not ['.', ..] and var name && Except?.Contains(name) != true && new DirectoryInfo(path).LinkTarget is null)
            .Order(StringComparer.Ordinal)
            .SelectMany(path => Repositories(path, depth - 1).Prepend(path).Where(IsRepository));
    }
}
