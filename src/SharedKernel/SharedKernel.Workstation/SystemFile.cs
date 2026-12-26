using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>A file that root installs with the permissions 0644, and what has its name now.</summary>
/// <param name="Path">The absolute path.</param>
/// <param name="Content">The content it should have.</param>
/// <param name="Previous">What has the name now, or <see langword="null"/>.</param>
/// <param name="HasRightAccess">Whether what has the name now belongs to the owner of the system and has the permissions 0644.</param>
internal sealed record SystemFile(string Path, ReadOnlyMemory<byte> Content, InstalledFile? Previous, bool HasRightAccess)
{
    /// <summary>Everyone can read the file, and only its owner can change it.</summary>
    public const UnixFileMode Mode = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>Gets whether the present file is copied to <see cref="Backup"/> before it is replaced.</summary>
    public bool KeepsPrevious { get; init; }

    /// <summary>Gets where the present file is kept.</summary>
    public string Backup => Path + ".before-workstation";

    /// <summary>Gets whether nothing is to be done.</summary>
    public bool IsInstalled => HasRightAccess && Previous is not null && Previous.Content.Span.SequenceEqual(Content.Span);

    /// <summary>Gets the part of a plan about the file. The digest is the one that <c>sha256sum</c> prints for the installed file.</summary>
    public string Description => $"install {Path} (SHA-256 {AuthorizedKeysText.Digest(Content.Span)})" + (KeepsPrevious ? $", and keep the present file as {Backup}" : string.Empty);

    /// <summary>
    /// Checks that a present file belongs to root and its group, because a backup and a restore through <c>install</c> would lose another one.
    /// </summary>
    /// <param name="observer">Runs <c>stat</c>, as the account.</param>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="path">The absolute path.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">The file belongs to another account or group, or <c>stat</c> failed.</exception>
    public static async Task RequireRoot(IProcessRunner observer, string systemRoot, string path, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo("/usr/bin/stat", "--format=%u:%g", "--", System.IO.Path.Join(systemRoot, path));
        var ownership = await HostProgram.Output(observer, startInfo, $"stat {path}", cancellationToken).ConfigureAwait(false);
        if (ownership.Trim() != "0:0")
        {
            throw new InvalidOperationException($"{path} must belong to root and its group, because a restore would not bring another owner or group back.");
        }
    }

    /// <summary>Checks that a present file is a regular one of root that no other account can change or exchange.</summary>
    /// <param name="observer">Runs <c>stat</c>, as the account.</param>
    /// <param name="systemRoot">The directory that holds the files of the system, whose owner the file must have.</param>
    /// <param name="path">The absolute path.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns><see langword="false"/> when nothing has the name.</returns>
    /// <exception cref="InvalidOperationException">The entry is another one, or <c>stat</c> failed.</exception>
    /// <exception cref="IOException">The status cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static async Task<bool> RequireProtected(IProcessRunner observer, string systemRoot, string path, CancellationToken cancellationToken)
    {
        RequireDirectories(systemRoot, path);
        if (InstalledFile.Status(System.IO.Path.Join(systemRoot, path)) is not { } status)
        {
            return false;
        }

        if (status.Type != UnixFileType.RegularFile
            || status.Owner != InstalledFile.Status(systemRoot)?.Owner
            || (status.Mode & HomeFileModes.WritableByOthers) != 0)
        {
            throw new InvalidOperationException($"{path} must be a regular file of root that neither its group nor others can write to.");
        }

        await RequireRoot(observer, systemRoot, path, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Checks the present directories from <c>/etc</c> down to a file, so no other account can decide where root installs it.</summary>
    /// <param name="systemRoot">The directory that holds the files of the system, whose owner every directory must have.</param>
    /// <param name="path">The absolute path of the file.</param>
    /// <exception cref="InvalidOperationException">A directory is a link, belongs to another account, or can be changed by another one.</exception>
    /// <exception cref="IOException">A directory cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static void RequireDirectories(string systemRoot, string path)
    {
        var owner = InstalledFile.Status(systemRoot)?.Owner;
        var directory = string.Empty;
        foreach (var name in path.Split('/')[1..^1])
        {
            directory = $"{directory}/{name}";

            // WHY: install creates a missing directory for root, and then everything below it is missing too.
            if (InstalledFile.Status(System.IO.Path.Join(systemRoot, directory)) is not { } status)
            {
                return;
            }

            if (status.Type != UnixFileType.Directory || status.Owner != owner || (status.Mode & HomeFileModes.WritableByOthers) != 0)
            {
                throw new InvalidOperationException($"{directory} must be a directory of root, not a link, and neither its group nor others may write to it.");
            }
        }
    }

    /// <summary>Reads what has the name now.</summary>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="systemRoot">The directory that holds the files of the system, whose owner every file must have.</param>
    /// <param name="path">The absolute path.</param>
    /// <param name="content">Returns the content that the file should have from the present one, or from <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">
    /// The name belongs to a link, a directory, or another entry that is not a regular file, the file does not belong to root and its group, or
    /// another account can change a directory above it.
    /// </exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static async Task<SystemFile> Read(
        IProcessRunner observer, string systemRoot, string path, Func<InstalledFile?, ReadOnlyMemory<byte>> content, CancellationToken cancellationToken)
    {
        RequireDirectories(systemRoot, path);
        var installed = System.IO.Path.Join(systemRoot, path);
        var previous = await InstalledFile.ReadSystem(installed, cancellationToken).ConfigureAwait(false);
        if (previous is not null)
        {
            await RequireRoot(observer, systemRoot, path, cancellationToken).ConfigureAwait(false);
        }

        var owner = InstalledFile.Status(systemRoot)?.Owner;
        return new SystemFile(path, content(previous), previous, previous?.Mode == Mode && InstalledFile.Status(installed)?.Owner == owner);
    }
}
