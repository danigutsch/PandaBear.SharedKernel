using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.IO;

/// <summary>
/// A Linux directory that is held open, so that a check of it and the work below it concern the same directory even when another process
/// moves it or puts a symbolic link in its place. It checks no owner and no mode; <see cref="ReadStatus"/> supplies them.
/// </summary>
/// <remarks>The paths of <see cref="PathOf"/> go through <c>/proc/self/fd</c>, so <c>/proc</c> must be mounted.</remarks>
[SupportedOSPlatform("linux")]
public sealed partial class LinuxHeldDirectory : IDisposable
{
    private bool _isLocked;

    private LinuxHeldDirectory(SafeFileHandle handle)
    {
        Handle = handle;
    }

    /// <summary>Gets a path of the directory itself that goes through the open descriptor.</summary>
    public string AnchorPath => string.Create(CultureInfo.InvariantCulture, $"/proc/self/fd/{Descriptor(Handle)}");

    /// <summary>Gets the descriptor.</summary>
    internal SafeFileHandle Handle { get; }

    /// <summary>Opens a directory from the root down without following a symbolic link in any component.</summary>
    /// <param name="path">An absolute path without empty, <c>.</c> or <c>..</c> components and without a trailing separator.</param>
    /// <returns>The held directory, which the caller disposes.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or not such a path.</exception>
    /// <exception cref="IOException">A component is a symbolic link, does not exist, is not a directory or cannot be opened.</exception>
    /// <exception cref="PlatformNotSupportedException">The operating system or its open flags are unsupported.</exception>
    public static LinuxHeldDirectory Open(string path)
    {
        RequireLinux();
        if (string.IsNullOrEmpty(path) || path.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(path)
            || Path.GetFullPath(path) != path || (path.Length > 1 && path[^1] == '/'))
        {
            throw new ArgumentException("The path must be absolute, without empty, '.' or '..' components and without a trailing separator.", nameof(path));
        }

        string[] components = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = LinuxFileEntry.OpenAt(LinuxFileEntry.WorkingDirectory, "/", directory: true, pathOnly: components.Length > 0);
        try
        {
            for (var index = 0; index < components.Length; index++)
            {
                // WHY: The directories on the way may be searchable but not readable for this user.
                var next = LinuxFileEntry.OpenAt(Descriptor(current), components[index], directory: true, pathOnly: index < components.Length - 1);
                current.Dispose();
                current = next;
            }

            return new LinuxHeldDirectory(current);
        }
        catch (IOException exception)
        {
            current.Dispose();
            throw new IOException($"The directory '{path}' cannot be opened. It must exist, and no part of its path may be a symbolic link.", exception);
        }
    }

    /// <summary>Reads the owner, the mode and the identity of the directory.</summary>
    /// <returns>The status.</returns>
    /// <exception cref="IOException">The status cannot be read.</exception>
    public UnixFileStatus ReadStatus() => UnixFileStatus.Read(Handle);

    /// <summary>
    /// Returns a path of an entry that reaches it through the held directory. The last component is an ordinary name, so a caller that must
    /// not follow a link opens it without following one, as <see cref="LinuxRegularFile"/> does. The path is valid until disposal.
    /// </summary>
    /// <param name="name">One name without a separator.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not one name.</exception>
    public string PathOf(string name)
    {
        RequireName(name);
        return $"{AnchorPath}/{name}";
    }

    /// <summary>Opens a directory below this one without following a symbolic link.</summary>
    /// <param name="name">One name without a separator.</param>
    /// <returns>The held directory, which the caller disposes, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not one name.</exception>
    /// <exception cref="IOException">The entry is a symbolic link or not a directory, or it cannot be opened.</exception>
    public LinuxHeldDirectory? OpenChild(string name) => Has(name) ? Child(name) : null;

    /// <summary>Opens a directory below this one like <see cref="OpenChild"/>, and creates it first when nothing has the name.</summary>
    /// <param name="name">One name without a separator.</param>
    /// <param name="mode">The mode of a new directory, which the umask can narrow. An existing one keeps its mode.</param>
    /// <returns>The held directory, which the caller disposes.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not one name.</exception>
    /// <exception cref="IOException">The entry is a symbolic link or not a directory, or it cannot be created or opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory cannot be created.</exception>
    public LinuxHeldDirectory OpenOrCreateChild(string name, UnixFileMode mode)
    {
        if (!Has(name))
        {
            Directory.CreateDirectory(PathOf(name), mode);
        }

        return Child(name);
    }

    /// <summary>
    /// Takes the exclusive advisory lock (<c>flock</c>) of the directory without waiting. It binds only programs that take the same lock, and
    /// ends with the disposal of this object or the process.
    /// </summary>
    /// <returns>Whether this object has the lock now.</returns>
    public bool TryLock()
    {
        const int exclusiveWithoutWaiting = 2 | 4;
        _isLocked = Lock(Handle, exclusiveWithoutWaiting) == 0;
        return _isLocked;
    }

    /// <summary>Reports whether a path still names this directory. A symbolic link in the last component does not.</summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether the entry at the path is this directory.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or contains a null character.</exception>
    /// <exception cref="IOException">The entry at the path cannot be read.</exception>
    public bool IsAt(string path)
    {
        try
        {
            var named = UnixFileStatus.ReadPath(path);
            var held = ReadStatus();
            return named.Inode == held.Inode && named.Device == held.Device;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Flushes the names in the directory to the disk, so that a rename survives a crash.</summary>
    /// <exception cref="IOException">The flush failed.</exception>
    public void Flush() => RandomAccess.FlushToDisk(Handle);

    /// <summary>Releases the lock and closes the directory.</summary>
    public void Dispose()
    {
        if (Handle.IsClosed)
        {
            return;
        }

        if (_isLocked)
        {
            // WHY: A child that was forked and has not yet executed its program shares the lock, so closing alone would not release it.
            const int release = 8;
            _ = Lock(Handle, release);
        }

        Handle.Dispose();
    }

    private static void RequireLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Holding a Linux directory requires Linux.");
        }
    }

    private static void RequireName(string name)
    {
        if (string.IsNullOrEmpty(name) || name is "." or ".." || name.Contains('/', StringComparison.Ordinal) || name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The entry must be one name without a separator.", nameof(name));
        }
    }

    private static int Descriptor(SafeFileHandle handle) => handle.DangerousGetHandle().ToInt32();

    private bool Has(string name)
    {
        try
        {
            _ = UnixFileStatus.ReadPath(PathOf(name));
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    private LinuxHeldDirectory Child(string name)
    {
        try
        {
            return new LinuxHeldDirectory(LinuxFileEntry.OpenAt(Descriptor(Handle), name, directory: true));
        }
        catch (IOException exception)
        {
            throw new IOException($"The entry '{name}' is not a directory that can be opened. A symbolic link is not followed.", exception);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "flock")]
    private static partial int Lock(SafeFileHandle file, int operation);
}
