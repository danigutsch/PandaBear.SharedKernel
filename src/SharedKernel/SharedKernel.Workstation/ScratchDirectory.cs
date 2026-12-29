using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates a private directory for one piece of work, outside the home directory. On Unix nothing is written when another account could
/// replace that directory.
/// </summary>
/// <param name="parent">The absolute directory that it is created in.</param>
/// <param name="variable">The variable that chooses the parent.</param>
internal sealed class ScratchDirectory(string parent, string variable = "TMPDIR")
{
    private const string Prefix = "sharedkernel-workstation-";
    private const string RuntimeVariable = "XDG_RUNTIME_DIR";

    /// <summary>Gets the one of this process.</summary>
    public static ScratchDirectory Default { get; } =
        Of(OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable(RuntimeVariable), Path.GetTempPath());

    /// <summary>Gets the directory that it is created in.</summary>
    public string Parent { get; } = parent;

    /// <summary>Gets the variable that chooses the parent.</summary>
    public string Variable { get; } = variable;

    /// <summary>Gets what makes the name of a new directory.</summary>
    public Func<string> Name { get; init; } = static () => Prefix + Guid.NewGuid().ToString("N");

    /// <summary>Runs work with the path of a new directory, and removes the directory.</summary>
    /// <param name="work">The work.</param>
    /// <returns>The result of the work.</returns>
    /// <exception cref="InvalidOperationException">Another account could replace the directory.</exception>
    /// <exception cref="IOException">The name is taken, or the work is done and the directory cannot be removed.</exception>
    public async Task<T> Use<T>(Func<string, Task<T>> work)
    {
        var path = Path.Join(Parent, Name());
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Create(path);
        }

        T result;
        try
        {
            result = await work(path).ConfigureAwait(false);
        }
        catch
        {
            // WHY: The caller needs the reason why the work failed, and not that of the removal.
            _ = Remove(path);
            throw;
        }

        return Remove(path) is { } problem ? throw new IOException($"The private directory {path} cannot be removed. Remove it yourself.", problem) : result;
    }

    /// <summary>Chooses the runtime directory when it exists, also when it is not safe, or else the temporary one.</summary>
    /// <param name="runtime">The runtime directory of the account, or <see langword="null"/>.</param>
    /// <param name="temporary">The temporary directory.</param>
    public static ScratchDirectory Of(string? runtime, string temporary) =>
        runtime is not null && Path.IsPathFullyQualified(runtime) && Path.Exists(runtime)
            ? new ScratchDirectory(Path.TrimEndingDirectorySeparator(runtime), RuntimeVariable)
            : new ScratchDirectory(Path.TrimEndingDirectorySeparator(temporary));

    /// <summary>Reports whether no other account except root can replace an entry of a directory.</summary>
    [UnsupportedOSPlatform("windows")]
    public static bool IsSafeParent(UnixFileType type, UnixFileMode mode, uint owner, bool isOwn) =>
        type == UnixFileType.Directory
        && ((isOwn && (mode & HomeFileModes.WritableByOthers) == 0) || ((isOwn || owner == 0) && mode.HasFlag(UnixFileMode.StickyBit)));

    /// <summary>Reports whether a new directory is private. It can have the set-group bit of its parent.</summary>
    [UnsupportedOSPlatform("windows")]
    public static bool IsPrivate(UnixFileType type, UnixFileMode mode, bool isOwn) =>
        type == UnixFileType.Directory && isOwn && (mode & ~UnixFileMode.SetGroup) == HomeFileModes.OwnerOnlyDirectory;

    private static Exception? Remove(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private void Create(string path)
    {
        if (!Check(Parent, static status => IsSafeParent(status.Type, status.SharedMode, status.Owner, status.IsOwnedByCurrentUser)))
        {
            throw new InvalidOperationException(
                $"{Parent} cannot hold private files. It must be a directory and no link, and either yours and not writable by others, or yours or that of root with the sticky bit. Set {Variable} to a directory of yours.");
        }

        // WHY: The call that creates a directory accepts one that is there already. The check after it refuses one that another account adds in between.
        if (Check(path, static _ => true))
        {
            throw new IOException($"{path} exists already, so it is not used for private files. Run the command again.");
        }

        Directory.CreateDirectory(path, HomeFileModes.OwnerOnlyDirectory);
        if (!Check(path, static status => IsPrivate(status.Type, status.Mode, status.IsOwnedByCurrentUser)))
        {
            _ = Remove(path);
            throw new InvalidOperationException($"{Parent} cannot hold private files. A new directory there is not private.");
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static bool Check(string path, Func<UnixFileStatus, bool> isRight)
    {
        try
        {
            return isRight(UnixFileStatus.ReadPath(path));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }
}
