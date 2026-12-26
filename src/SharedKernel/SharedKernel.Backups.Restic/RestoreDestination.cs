using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>A new owner-only directory for the files of a restore, which is removed with its content on disposal.</summary>
[SupportedOSPlatform("linux")]
internal sealed class RestoreDestination : IDisposable
{
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly UnixFileStatus _identity;

    private RestoreDestination(string path)
    {
        Path = path;
        _identity = UnixFileStatus.ReadPath(path);
    }

    /// <summary>Gets the path of the directory.</summary>
    public string Path { get; }

    /// <summary>Creates the directory in the directory for temporary files.</summary>
    /// <param name="home">The home directory, which must not hold the restored files, because the next backup would then contain them.</param>
    /// <exception cref="InvalidOperationException">The directory for temporary files is not suitable.</exception>
    public static RestoreDestination Create(string home)
    {
        RequireSafeParent(System.IO.Path.GetTempPath(), home);

        // WHY: This call always makes a new directory of mode 0700 with a random name; it never takes one that exists.
        return new RestoreDestination(Directory.CreateTempSubdirectory("restore-proof-").FullName);
    }

    /// <summary>Checks that nobody else can replace a directory in <paramref name="parent"/>, and that it is not below the home directory.</summary>
    /// <param name="parent">The directory.</param>
    /// <param name="home">The home directory, or <see langword="null"/> when the parent can be below it.</param>
    /// <exception cref="InvalidOperationException">The directory is not suitable.</exception>
    public static void RequireSafeParent(string parent, string? home)
    {
        var resolved = FilePaths.ResolveLinks(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(parent)));
        UnixFileStatus? homeStatus = home is null ? null : UnixFileStatus.ReadPath(FilePaths.ResolveLinks(home));
        for (var directory = new DirectoryInfo(resolved); directory is not null; directory = directory.Parent)
        {
            var status = UnixFileStatus.ReadPath(directory.FullName);
            if (homeStatus is { } other && IsSame(status, other))
            {
                throw new InvalidOperationException("The directory for temporary files is below the home directory. Set TMPDIR to a directory outside it.");
            }

            var isShared = (status.Mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0 && !status.Mode.HasFlag(UnixFileMode.StickyBit);
            if (isShared || (status.Owner != 0 && !status.IsOwnedByCurrentUser))
            {
                throw new InvalidOperationException($"Another account can replace files in {directory.FullName}, so nothing is written below it.");
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="IOException">Another directory took the place of this one, or a file cannot be removed.</exception>
    public void Dispose()
    {
        if (!IsSame(UnixFileStatus.ReadPath(Path), _identity))
        {
            throw new IOException($"The restore directory {Path} was replaced and is not removed.");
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
