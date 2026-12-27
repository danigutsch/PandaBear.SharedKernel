using System.Buffers;
using System.Globalization;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Finds the Git repositories below a directory of the home directory. A hidden directory, a symbolic link, and a worktree, whose <c>.git</c> is
/// a file, do not count. Only the running account or root may be able to change a directory that is searched or could be a repository, because
/// its entries decide what an agent may do.
/// </summary>
/// <param name="Below">The directory below the home directory.</param>
/// <param name="Depth">How many levels are searched.</param>
/// <param name="Except">The names of directories that are left out with everything in them.</param>
/// <param name="Entries">
/// The paths in each repository that are returned, or <see langword="null"/> for the repository itself, which then is not searched further.
/// </param>
/// <param name="Existing">Whether a path that does not exist is left out.</param>
internal sealed record RepositorySearch(string Below, int Depth = 1, string[]? Except = null, string[]? Entries = null, bool Existing = false)
{
    /// <summary>The most levels that can be searched.</summary>
    public const int MaxDepth = 5;

    /// <summary>The most repositories that can be found.</summary>
    public const int MaxRepositories = 500;

    private static readonly SearchValues<char> Pattern = SearchValues.Create("*?[]{}");

    /// <summary>Gets whether no path can leave its directory and the depth is in its range.</summary>
    public bool IsValid => DeclarationRules.IsRelativePath(Below) && Depth is >= 1 and <= MaxDepth && (Entries ?? []).All(DeclarationRules.IsRelativePath);

    /// <summary>Returns the absolute paths, each directory before the ones in it.</summary>
    /// <param name="home">The home directory.</param>
    /// <exception cref="InvalidOperationException">
    /// A path has a symbolic link or could be read as a pattern, another account can change a searched directory, or there are too many
    /// repositories.
    /// </exception>
    /// <exception cref="IOException">A directory cannot be read.</exception>
    public IEnumerable<string> Find(string home)
    {
        var below = RepositoryPath.Parse(Below);
        var start = below.ResolveUnder(home);

        // WHY: The place holds only the directories above the first one that is searched.
        using var location = HomeLocation.Find(new HomeDescent(home, below, AllowsGroupWrite: false));
        if (location is null || !Directory.Exists(start))
        {
            return [];
        }

        RequireTrusted(start);
        string[] repositories = [.. Repositories(start, Depth).Select(Path.GetFullPath).Take(MaxRepositories + 1)];
        return repositories.Length <= MaxRepositories
            ? [.. repositories.SelectMany(repository => Paths(repository)).Where(path => !Existing || Path.Exists(path))]
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{Below} has more than {MaxRepositories} repositories."));
    }

    private static bool IsRepository(string path) => new DirectoryInfo(Path.Join(path, ".git")) is { Exists: true, LinkTarget: null };

    /// <summary>Returns a path for a message, without a character that could change the terminal.</summary>
    private static string Shown(string path) => JsonEncodedText.Encode(path).Value;

    private static void RequireTrusted(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = new WindowsEngineFileAccess().CheckAncestor(directory, isEnclosed: false);
        }
        else
        {
            TrustedStatus.Require(UnixFileStatus.ReadPath(directory), Shown(directory), "The repositories decide what an agent may do");
        }
    }

    private IEnumerable<string> Paths(string repository)
    {
        // WHY: The agent reads the path as a pattern, which would then name something else.
        if (IsPattern(repository))
        {
            throw new InvalidOperationException($"The repository {Shown(repository)} has a control character or one of * ? [ ] {{ }} in its path, which an agent reads as a pattern.");
        }

        return Entries is null ? [repository] : Entries.Select(entry => Entry(repository, entry));
    }

    /// <summary>Reports whether a path has a control character, or a character that an agent reads as a pattern.</summary>
    internal static bool IsPattern(string path) => path.AsSpan().ContainsAny(Pattern) || path.Any(char.IsControl);

    private static string Entry(string repository, string entry)
    {
        try
        {
            return Path.GetFullPath(RepositoryPath.Parse(entry).ResolveUnder(repository));
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException($"The repository {Shown(repository)} has a symbolic link at {entry}, which is not followed.");
        }
    }

    private IEnumerable<string> Repositories(string directory, int depth) => Directory.EnumerateDirectories(directory)
        .Where(path => Path.GetFileName(path) is not ['.', ..] and var name && Except?.Contains(name) != true && new DirectoryInfo(path).LinkTarget is null)
        .Order(StringComparer.Ordinal)
        .SelectMany(path => Found(path, depth - 1));

    /// <summary>Returns the directory when it is a repository, and the repositories up to a depth in it.</summary>
    private IEnumerable<string> Found(string directory, int depth)
    {
        // WHY: Whoever can write to the directory decides whether it is a repository, so this comes before any look into it.
        RequireTrusted(directory);
        var isRepository = IsRepository(directory);
        var inner = depth == 0 || (isRepository && Entries is null) ? [] : Repositories(directory, depth);
        return isRepository ? inner.Prepend(directory) : inner;
    }
}
