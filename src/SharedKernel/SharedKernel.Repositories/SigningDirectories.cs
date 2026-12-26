using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>The directories of a repository that whoever wrote the commits can also write.</summary>
internal sealed class SigningDirectories
{
    private readonly string[] _roots;

    /// <summary>Takes the working tree and the Git directories of a checkout.</summary>
    /// <param name="workTree">The top directory of the checkout.</param>
    /// <param name="gitDirectory">The Git directory of the checkout.</param>
    /// <param name="commonDirectory">The Git directory that linked worktrees share. The checkout around it counts, too.</param>
    public SigningDirectories(string workTree, string gitDirectory, string commonDirectory)
    {
        var mainWorkTree = Path.GetFileName(commonDirectory) == ".git" ? Path.GetDirectoryName(commonDirectory) : null;
        _roots = [.. new[] { workTree, gitDirectory, commonDirectory, mainWorkTree ?? workTree }.SelectMany(static root => (string[])[Path.GetFullPath(root), FilePaths.ResolveLinks(root)])];
    }

    /// <summary>
    /// Refuses a file that the configuration of the person names inside the repository, also when only a link on the way to
    /// it is inside.
    /// </summary>
    /// <param name="setting">The name of the setting.</param>
    /// <param name="path">The fully qualified path.</param>
    /// <exception cref="InvalidOperationException">The path reaches into the repository.</exception>
    /// <exception cref="IOException">The path has too many links.</exception>
    public void RequireOutside(string setting, string path)
    {
        var current = Path.GetFullPath(path);
        for (var links = 0; links <= FilePaths.MaxLinks; links++)
        {
            if (Ancestors(current).Any(ancestor => _roots.Contains(ancestor, StringComparer.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"{setting} names a file inside the repository, which whoever wrote the commits can replace. Keep the file outside of it.");
            }

            if (Ancestors(current).Reverse().FirstOrDefault(static ancestor => new FileInfo(ancestor).LinkTarget is not null) is not { } link)
            {
                return;
            }

            var target = Path.GetFullPath(new FileInfo(link).LinkTarget!, Path.GetDirectoryName(link)!);
            current = Path.GetFullPath(Path.GetRelativePath(link, current), target);
        }

        throw new IOException($"{setting} names a path with too many links.");
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            yield return current;
        }
    }
}
