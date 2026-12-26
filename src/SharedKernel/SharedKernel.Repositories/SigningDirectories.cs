using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>The directories of a repository that whoever wrote the commits can also write.</summary>
/// <param name="directories">
/// Full paths of the working tree and the Git directories of a checkout. For a path in a <c>.git</c> directory, such as that
/// of a linked worktree or a submodule, the checkout around that directory counts, too.
/// </param>
internal sealed class SigningDirectories(params IEnumerable<string> directories)
{
    private const string GitName = ".git";
    private const string LinkPrefix = "gitdir: ";
    private const int MaxLinkFileBytes = 8 * 1024;
    private readonly string[] _roots =
    [
        .. directories.SelectMany(static directory => (string[])[Path.GetFullPath(directory), FilePaths.ResolveLinks(directory)])
            .SelectMany(static directory => FindCheckouts(directory).Prepend(directory))
            .Distinct(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Finds the directories around a path without Git, so that not even the first Git is a program of the repository. Every
    /// checkout on the way up counts, because Git skips a <c>.git</c> that it cannot use.
    /// </summary>
    /// <exception cref="IOException">The path has too many links.</exception>
    public static SigningDirectories Around(string directory)
    {
        var checkouts = Ancestors(FilePaths.ResolveLinks(directory)).Where(static path => Path.Exists(Path.Join(path, GitName))).ToArray();
        return new SigningDirectories([directory, .. checkouts, .. checkouts.Select(FindLinkedDirectory).OfType<string>()]);
    }

    /// <summary>
    /// Returns whether a path is outside the repository, also with every link on the way to it. A path that cannot be
    /// resolved is not.
    /// </summary>
    public bool IsOutside(string path)
    {
        try
        {
            var current = Path.GetFullPath(path);
            for (var links = 0; links <= FilePaths.MaxLinks; links++)
            {
                if (Ancestors(current).Any(ancestor => _roots.Contains(ancestor, StringComparer.OrdinalIgnoreCase)))
                {
                    return false;
                }

                if (Ancestors(current).Reverse().FirstOrDefault(static ancestor => new FileInfo(ancestor).LinkTarget is not null) is not { } link)
                {
                    return true;
                }

                var target = Path.GetFullPath(new FileInfo(link).LinkTarget!, Path.GetDirectoryName(link)!);
                current = Path.GetFullPath(Path.GetRelativePath(link, current), target);
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Refuses a file that the configuration of the person names inside the repository, also when only a link on the way to
    /// it is inside.
    /// </summary>
    /// <param name="setting">The name of the setting.</param>
    /// <param name="path">The fully qualified path.</param>
    /// <exception cref="InvalidOperationException">The path reaches into the repository, or it cannot be resolved.</exception>
    public void RequireOutside(string setting, string path)
    {
        if (!IsOutside(path))
        {
            throw new InvalidOperationException(
                $"{setting} names a file inside the repository, which whoever wrote the commits can replace, or a path that cannot be resolved. Keep the file outside of it.");
        }
    }

    /// <summary>Returns the directory around each <c>.git</c> on the way to a path.</summary>
    private static IEnumerable<string> FindCheckouts(string path) =>
        Ancestors(path).Where(static ancestor => Path.GetFileName(ancestor) == GitName).Select(Path.GetDirectoryName).OfType<string>();

    /// <summary>Returns the Git directory that a <c>.git</c> file names, or that a <c>.git</c> link leads to.</summary>
    private static string? FindLinkedDirectory(string checkout)
    {
        var entry = Path.Join(checkout, GitName);
        if (Directory.Exists(entry))
        {
            return entry;
        }

        if (new FileInfo(entry).Length is 0 or > MaxLinkFileBytes)
        {
            return null;
        }

        var text = File.ReadAllText(entry);
        return text.StartsWith(LinkPrefix, StringComparison.Ordinal) && text[LinkPrefix.Length..].TrimEnd('\r', '\n') is { Length: > 0 } target
            ? Path.GetFullPath(target, checkout)
            : null;
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            yield return current;
        }
    }
}
