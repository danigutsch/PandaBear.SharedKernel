using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The content and the permissions that a file had when it was read.</summary>
/// <param name="Content">The content.</param>
/// <param name="Mode">The permissions, or <see langword="null"/> on Windows.</param>
/// <param name="Inode">The number that identifies the file, or 0 on Windows.</param>
internal sealed record InstalledFile(ReadOnlyMemory<byte> Content, UnixFileMode? Mode, ulong Inode = 0)
{
    /// <summary>The largest file that is read, in bytes.</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>Gets the permissions as they concern other accounts, or <see langword="null"/> when the file was not read as a file of the account on Unix.</summary>
    public UnixFileMode? SharedMode { get; private init; }

    /// <summary>Gets the path of a second name that an interrupted run left, or <see langword="null"/>.</summary>
    public string? Leftover { get; private init; }

    /// <summary>Gets what tells the file that was read from another one and from a later state of it, or <see langword="null"/> when it was not read as a file of the account.</summary>
    public string? Identity { get; private init; }

    /// <summary>
    /// Reads a file that the account owns, without following a symbolic link in its name. A link, a directory, a device, a file of another
    /// account, and a file with several names are refused, because replacing or merging one would change something else. A second name that
    /// an interrupted run left is allowed.
    /// </summary>
    /// <returns>The file, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The entry is not such a file, or it is too large.</exception>
    public static async Task<InstalledFile?> Read(string path, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Exists(path) || new FileInfo(path).LinkTarget is not null
                ? await ReadToEnd(Open(path), cancellationToken).ConfigureAwait(false)
                : null;
        }

        if (Status(path) is null)
        {
            return null;
        }

        using var handle = Open(path);
        var status = UnixFileStatus.Read(handle);
        var leftover = status is { IsOwnedByCurrentUser: true, LinkCount: 2 } ? LeftoverName.Find(path, status) : null;
        Require(status.IsOwnedByCurrentUser, hasOtherNames: status.LinkCount != 1 && leftover is null);
        var file = await ReadToEnd(handle, cancellationToken).ConfigureAwait(false);
        return file with { Mode = status.Mode, SharedMode = status.SharedMode, Inode = status.Inode, Leftover = leftover };
    }

    /// <summary>
    /// Returns what tells a file from another one and from a later state of it: the inode, the time of the last write, and the time of the last
    /// change.
    /// </summary>
    /// <param name="written">The time of the last write in UTC.</param>
    /// <param name="status">The status.</param>
    // WHY: A program can set the time of the last write, but not the time of the last change.
    [UnsupportedOSPlatform("windows")]
    public static string IdentityOf(DateTime written, UnixFileStatus status) =>
        string.Create(CultureInfo.InvariantCulture, $"{status.Inode:x}.{IdentityOf(written)}.{status.ChangeTime.UtcTicks:x}");

    /// <summary>Returns the time of the last write, which is all that tells a file from another one on Windows.</summary>
    /// <param name="written">The time of the last write in UTC.</param>
    public static string IdentityOf(DateTime written) => string.Create(CultureInfo.InvariantCulture, $"{written.Ticks:x}");

    /// <summary>Requires that a file belongs to the account and has no other name.</summary>
    /// <param name="isOwned">Whether the account owns the file.</param>
    /// <param name="hasOtherNames">Whether the file has a name that no interrupted run left.</param>
    /// <exception cref="InvalidOperationException">The file must not be read or replaced.</exception>
    public static void Require(bool isOwned, bool hasOtherNames)
    {
        if (!isOwned)
        {
            throw new InvalidOperationException("The file belongs to another account, so it is not read or replaced.");
        }

        if (hasOtherNames)
        {
            throw new InvalidOperationException(
                "The file has several names (hard links), and the others were not left by an interrupted run, so it is not read or replaced. Remove the other names first.");
        }
    }

    /// <summary>Reads a file like <see cref="Read"/>, and first removes a second name that an interrupted run left. The caller has the lock.</summary>
    /// <returns>The file, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="IOException">The file cannot be read, or the second name cannot be removed.</exception>
    /// <exception cref="InvalidOperationException">The entry is not such a file, or it is too large.</exception>
    public static async Task<InstalledFile?> ReadAndTidy(string path, CancellationToken cancellationToken)
    {
        var file = await Read(path, cancellationToken).ConfigureAwait(false);
        if (file?.Leftover is null)
        {
            return file;
        }

        File.Delete(file.Leftover);
        return file with { Leftover = null };
    }

    /// <summary>Reads a file of any owner without following a symbolic link in its name.</summary>
    /// <returns>The file, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The entry is not a regular file, or it is too large.</exception>
    [UnsupportedOSPlatform("windows")]
    public static async Task<InstalledFile?> ReadSystem(string path, CancellationToken cancellationToken) => Status(path) is { } status
        ? new InstalledFile(await ReadContent(path, cancellationToken).ConfigureAwait(false), status.Mode, status.Inode)
        : null;

    /// <summary>Reports whether two readings found the same content and the same permissions, or both found nothing.</summary>
    public static bool AreSame(InstalledFile? first, InstalledFile? second) =>
        first is null || second is null
            ? first is null && second is null
            : first.Mode == second.Mode && first.Content.Span.SequenceEqual(second.Content.Span);

    /// <summary>Reads a regular file of any owner without following a symbolic link in its name.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The entry is not a regular file, or it is too large.</exception>
    public static async Task<ReadOnlyMemory<byte>> ReadContent(string path, CancellationToken cancellationToken)
    {
        using var handle = Open(path);
        var file = await ReadToEnd(handle, cancellationToken).ConfigureAwait(false);
        return file.Content;
    }

    /// <summary>Returns the status of the entry at a path, or <see langword="null"/> when nothing has the name.</summary>
    /// <exception cref="IOException">The status cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static UnixFileStatus? Status(string path)
    {
        try
        {
            return UnixFileStatus.ReadPath(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static SafeFileHandle Open(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            // WHY: Windows answers the opening of a directory with a denied access, which would send the user to the permissions.
            return new FileInfo(path) is { LinkTarget: null } && !Directory.Exists(path) ? File.OpenHandle(path) : throw NotRegular();
        }

        // WHY: Opening a named pipe or a device could wait or have an effect.
        if (Status(path) is not { Type: UnixFileType.RegularFile } named)
        {
            throw NotRegular();
        }

        var handle = OperatingSystem.IsLinux() ? LinuxRegularFile.OpenRead(path) : File.OpenHandle(path);
        var held = UnixFileStatus.Read(handle);
        if (held.Inode == named.Inode && held.Device == named.Device)
        {
            return handle;
        }

        handle.Dispose();
        throw new IOException("The file was replaced while it was opened.");
    }

    private static async Task<InstalledFile> ReadToEnd(SafeFileHandle handle, CancellationToken cancellationToken)
    {
        FileStream stream = new(handle, FileAccess.Read, bufferSize: 0);
        await using (stream.ConfigureAwait(false))
        {
            var content = await BoundedReader.ReadToEnd(stream, MaxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The file is larger than 16 MiB.");

            // WHY: The identity comes from the open file after the read, so a change during the read does not count as the state before it.
            var written = File.GetLastWriteTimeUtc(handle);
            return new InstalledFile(content, null) { Identity = OperatingSystem.IsWindows() ? IdentityOf(written) : IdentityOf(written, UnixFileStatus.Read(handle)) };
        }
    }

    private static InvalidOperationException NotRegular() => new("There is no regular file with this name, and a symbolic link is not followed.");
}
