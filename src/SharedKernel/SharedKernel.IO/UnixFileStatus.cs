using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO;

/// <summary>
/// The type, owner, permissions and link count that a Unix filesystem holds for one entry. It is a snapshot: another process
/// can change the entry afterwards. Linux and macOS on x64 and arm64 are supported; every other operating system is refused.
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class UnixFileStatus
{
    private const UnixFileMode Permissions = (UnixFileMode)0xFFF;

    private const UnixFileMode GroupAndOthers = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>Interprets the values of the operating system's own structure.</summary>
    internal UnixFileStatus(uint mode, uint owner, ulong linkCount, ulong device, ulong inode)
    {
        Type = (mode & 0xF000) switch
        {
            0x8000 => UnixFileType.RegularFile,
            0x4000 => UnixFileType.Directory,
            0xA000 => UnixFileType.SymbolicLink,
            0x1000 => UnixFileType.NamedPipe,
            0xC000 => UnixFileType.Socket,
            0x2000 => UnixFileType.CharacterDevice,
            0x6000 => UnixFileType.BlockDevice,
            _ => UnixFileType.Unknown,
        };
        Mode = (UnixFileMode)mode & Permissions;
        Owner = owner;
        LinkCount = linkCount;
        Device = device;
        Inode = inode;
    }

    /// <summary>Gets what the entry is.</summary>
    public UnixFileType Type { get; }

    /// <summary>Gets the permission bits, including the set-user, set-group and sticky bits.</summary>
    public UnixFileMode Mode { get; }

    /// <summary>
    /// Gets <see cref="Mode"/> as it concerns other accounts: without the right of the group to write when the running account owns the entry
    /// and is the only one in its group. Linux distributions such as Ubuntu give each account such a group and a umask of 002. A check of who can
    /// change an entry uses this value, and a check of the exact permissions uses <see cref="Mode"/>. An access list, a group of a directory
    /// service, and macOS keep the right.
    /// </summary>
    public UnixFileMode SharedMode => HasPrivateGroup ? Mode & ~UnixFileMode.GroupWrite : Mode;

    /// <summary>Gets the numeric user that owns the entry.</summary>
    public uint Owner { get; }

    /// <summary>Gets the number of names (hard links) that the entry has. It is 0 for a held file whose last name was removed.</summary>
    public ulong LinkCount { get; }

    /// <summary>
    /// Gets a number for the filesystem that holds the entry. Together with <see cref="Inode"/> it tells whether two entries
    /// that exist at the same time are the same one. Compare it only with other values of this property.
    /// </summary>
    public ulong Device { get; }

    /// <summary>Gets the number of the entry within its filesystem.</summary>
    public ulong Inode { get; }

    /// <summary>
    /// Gets when the content, the permissions, the owner, or a name of the entry last changed, in steps of 100 nanoseconds. The kernel sets
    /// it, and a program that sets the time of the last write back moves this one. The clock of the file system can be coarser.
    /// </summary>
    public DateTimeOffset ChangeTime { get; internal init; }

    /// <summary>Gets a value indicating whether the group can write but holds only the running account, which owns the entry.</summary>
    internal bool HasPrivateGroup { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Mode"/> gives the group and others no permission.</summary>
    public bool IsOwnerOnly => (Mode & GroupAndOthers) == 0;

    /// <summary>Gets a value indicating whether the process's effective user owns the entry. Root owns only its own entries.</summary>
    public bool IsOwnedByCurrentUser => Owner == UnixStat.EffectiveUser();

    /// <summary>Reads the status of a held file or directory, whatever its name refers to by now.</summary>
    /// <param name="handle">An open handle. The caller keeps ownership.</param>
    /// <returns>The status of the held entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="handle"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="handle"/> is closed.</exception>
    /// <exception cref="IOException">The handle is invalid, or the filesystem did not supply the status.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is neither Linux nor macOS, or it is Linux with a C library that has no <c>statx</c>.</exception>
    public static UnixFileStatus Read(SafeFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return UnixStat.Read(handle);
    }

    /// <summary>
    /// Reads the status of the entry that a path names, without opening it. A symbolic link in the final component is
    /// described itself, never followed; links in the directories before it are followed. Prefer
    /// <see cref="Read(SafeFileHandle)"/> when the decision is about a file that is then read.
    /// </summary>
    /// <param name="path">An absolute or relative path.</param>
    /// <returns>The status of the entry.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or contains a null character.</exception>
    /// <exception cref="FileNotFoundException">Nothing exists at the path.</exception>
    /// <exception cref="IOException">The status cannot be read, for example because a directory on the path denies access.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system is neither Linux nor macOS, or it is Linux with a C library that has no <c>statx</c>.</exception>
    public static UnixFileStatus ReadPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A path cannot contain a null character.", nameof(path));
        }

        return UnixStat.ReadPath(path);
    }
}
