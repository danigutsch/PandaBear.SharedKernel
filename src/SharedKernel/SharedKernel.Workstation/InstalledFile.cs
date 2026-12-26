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

    /// <summary>
    /// Reads a file that the account owns, without following a symbolic link in its name. A link, a directory, a device, a file of another
    /// account, and a file with several names are refused, because replacing or merging one would change something else.
    /// </summary>
    /// <returns>The file, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The entry is not such a file, or it is too large.</exception>
    public static async Task<InstalledFile?> Read(string path, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Exists(path) || new FileInfo(path).LinkTarget is not null
                ? new InstalledFile(await ReadContent(path, cancellationToken).ConfigureAwait(false), null)
                : null;
        }

        if (Status(path) is null)
        {
            return null;
        }

        using var handle = Open(path);
        var status = UnixFileStatus.Read(handle);
        return !status.IsOwnedByCurrentUser || status.LinkCount != 1
            ? throw new InvalidOperationException("The file belongs to another account or has several names (hard links), so it is not read or replaced.")
            : new InstalledFile(await ReadToEnd(handle, cancellationToken).ConfigureAwait(false), status.Mode, status.Inode);
    }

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
        return await ReadToEnd(handle, cancellationToken).ConfigureAwait(false);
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
            return new FileInfo(path) is { LinkTarget: null } ? File.OpenHandle(path) : throw NotRegular();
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

    private static async Task<ReadOnlyMemory<byte>> ReadToEnd(SafeFileHandle handle, CancellationToken cancellationToken)
    {
        FileStream stream = new(handle, FileAccess.Read, bufferSize: 0);
        await using (stream.ConfigureAwait(false))
        {
            return await BoundedReader.ReadToEnd(stream, MaxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The file is larger than 16 MiB.");
        }
    }

    private static InvalidOperationException NotRegular() => new("There is no regular file with this name, and a symbolic link is not followed.");
}
