using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>An owner-only directory for the files of a restore. Unless it is kept, it is removed with its content on disposal.</summary>
[SupportedOSPlatform("linux")]
internal sealed class RestoreDestination : IDisposable
{
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly UnixFileStatus _identity;

    private RestoreDestination(string path, bool isKept)
    {
        Path = path;
        IsKept = isKept;
        _identity = UnixFileStatus.ReadPath(path);
    }

    /// <summary>Gets the path of the directory.</summary>
    public string Path { get; }

    /// <summary>Gets a value indicating whether the directory stays after disposal.</summary>
    public bool IsKept { get; }

    /// <summary>Creates the target, or a directory with a random name in the directory for temporary files.</summary>
    /// <param name="output">Where the files go, and whether they are kept.</param>
    /// <param name="temporary">The directory for temporary files.</param>
    /// <param name="home">The home directory, which must not hold the restored files, because the next backup would then contain them.</param>
    /// <param name="root">The repository root, which must not hold files that are kept.</param>
    /// <param name="sources">
    /// The roots of the backups of this machine, which must not hold files that are kept, because the next backup would then contain them. A
    /// root that leads to <c>/</c> is not compared.
    /// </param>
    /// <exception cref="InvalidOperationException">The target or the directory for temporary files is not suitable.</exception>
    /// <exception cref="IOException">The target is not a private directory, or a directory above it does not exist.</exception>
    public static RestoreDestination Create(RestoreOutput output, string temporary, string home, string root, params IEnumerable<string> sources)
    {
        var (place, hint) = output.Target is null ? ("The directory for temporary files", " Set TMPDIR to a directory outside it.") : ("The target", string.Empty);
        List<(string Directory, string Problem)> outside =
        [
            (home, $"{place} is the home directory or below it.{hint}"),
            (root, $"{place} is the repository or below it.{hint}"),
        ];
        List<(string Directory, string Problem)> missing = [];
        if (output.Target is not null || output.KeepsTemporaryFiles)
        {
            var roots = sources.Select(static source => FilePaths.ResolveLinks(source)).Where(static source => source != "/");
            foreach (var source in roots)
            {
                (Directory.Exists(source) ? outside : missing).Add((source, $"{place} is the root of a backup or below it.{hint}"));
            }
        }

        if (output.Target is not null)
        {
            return new RestoreDestination(CreateTarget(output.Target, outside, missing), isKept: true);
        }

        // WHY: The directory is created below the path that was checked, so a link that changes afterwards leads nowhere else.
        var parent = RequireSafeParent(temporary, home);
        if (output.KeepsTemporaryFiles)
        {
            RequireSafeParent(parent, outside);
        }

        return new RestoreDestination(PrivateDirectory.Create(System.IO.Path.Join(parent, $"restore-proof-{Guid.NewGuid():N}")).FullName, output.KeepsTemporaryFiles);
    }

    /// <summary>Checks that nobody else can replace a directory in <paramref name="parent"/>, and that it is not below the home directory.</summary>
    /// <param name="parent">The directory.</param>
    /// <param name="home">The home directory, or <see langword="null"/> when the parent can be below it.</param>
    /// <returns>The path of the parent without links.</returns>
    /// <exception cref="InvalidOperationException">The directory is not suitable.</exception>
    public static string RequireSafeParent(string parent, string? home) =>
        RequireSafeParent(parent, home is null ? [] : [(home, "The directory for temporary files is below the home directory. Set TMPDIR to a directory outside it.")]);

    /// <summary>Checks that nobody else can replace a directory in <paramref name="parent"/>, and that it is neither one of some directories nor below one.</summary>
    /// <returns>The path of the parent without links.</returns>
    private static string RequireSafeParent(string parent, IReadOnlyList<(string Directory, string Problem)> outside)
    {
        var resolved = FilePaths.ResolveLinks(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(parent)));
        var forbidden = outside.Select(static other => (Status: UnixFileStatus.ReadPath(FilePaths.ResolveLinks(other.Directory)), other.Problem)).ToArray();
        for (var directory = new DirectoryInfo(resolved); directory is not null; directory = directory.Parent)
        {
            var status = UnixFileStatus.ReadPath(directory.FullName);
            if (Array.Find(forbidden, other => IsSame(status, other.Status)).Problem is { } problem)
            {
                throw new InvalidOperationException(problem);
            }

            var isShared = (status.SharedMode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0 && !status.Mode.HasFlag(UnixFileMode.StickyBit);
            if (isShared || (status.Owner != 0 && !status.IsOwnedByCurrentUser))
            {
                throw new InvalidOperationException($"Another account can replace files in {directory.FullName}, so nothing is written below it.");
            }
        }

        return resolved;
    }

    /// <summary>Creates or takes the target and checks it again afterwards.</summary>
    private static string CreateTarget(
        string target, IReadOnlyList<(string Directory, string Problem)> outside, List<(string Directory, string Problem)> missing)
    {
        var path = System.IO.Path.TrimEndingDirectorySeparator(target);
        if (!BackupRules.IsText(target, 4096)
            || !System.IO.Path.IsPathFullyQualified(path)
            || path.Split('/').Any(static part => part is "." or "..")
            || System.IO.Path.GetDirectoryName(path) is not { } directory)
        {
            throw new InvalidOperationException("The target must be the absolute path of a directory, without . and .. segments.");
        }

        var place = System.IO.Path.Join(RequireSafeParent(directory, outside), System.IO.Path.GetFileName(path));

        // WHY: A directory that does not exist has no inode to compare, but the target would become it.
        if (missing.Find(other => other.Directory == place).Problem is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        var created = PrivateDirectory.Create(place).FullName;

        // WHY: The entry could exist already or have changed since the parent was checked, so what is there now decides.
        if (RequireSafeParent(created, outside) != created || Directory.EnumerateFileSystemEntries(created).Any())
        {
            throw new InvalidOperationException("The target is not empty.");
        }

        return created;
    }

    /// <inheritdoc />
    /// <exception cref="IOException">Another directory took the place of this one, or a file cannot be removed.</exception>
    public void Dispose()
    {
        if (!IsSame(UnixFileStatus.ReadPath(Path), _identity))
        {
            throw new IOException($"The restore directory {Path} was replaced and is left as it is.");
        }

        if (IsKept)
        {
            // WHY: The restored files can hold secrets, whatever mode the restore gave the directory.
            File.SetUnixFileMode(Path, Owner);
            return;
        }

        Unlock(new DirectoryInfo(Path));
        Directory.Delete(Path, recursive: true);
    }

    /// <summary>Gives the owner access to every restored directory, because restic restores the modes of the source too.</summary>
    private static void Unlock(DirectoryInfo directory)
    {
        directory.UnixFileMode |= Owner;
        foreach (var child in directory.EnumerateDirectories().Where(static child => child.LinkTarget is null))
        {
            Unlock(child);
        }
    }

    private static bool IsSame(UnixFileStatus first, UnixFileStatus second) => first.Inode == second.Inode && first.Device == second.Device;
}
