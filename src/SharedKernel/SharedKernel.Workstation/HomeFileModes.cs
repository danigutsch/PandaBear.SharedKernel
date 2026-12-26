namespace SharedKernel.Workstation;

/// <summary>Decides the Unix permissions of files and directories of the home directory.</summary>
internal static class HomeFileModes
{
    /// <summary>Only the owner can read and write.</summary>
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Only the owner can list, change, and enter.</summary>
    public const UnixFileMode OwnerOnlyDirectory = OwnerOnly | UnixFileMode.UserExecute;

    /// <summary>The group and others can write.</summary>
    public const UnixFileMode WritableByOthers = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;

    private const UnixFileMode Readable = OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>Returns the permissions of a file that is written.</summary>
    /// <param name="access">Which permissions the file has.</param>
    /// <param name="isExecutable">Whether the file can be run.</param>
    /// <param name="installed">The permissions of the replaced file, or <see langword="null"/>.</param>
    public static UnixFileMode Desired(HomeFileAccess access, bool isExecutable, UnixFileMode? installed) => access switch
    {
        HomeFileAccess.OwnerOnly => OwnerOnly,
        HomeFileAccess.Kept when installed is { } mode => mode & ~WritableByOthers,
        _ => isExecutable ? Readable | Executable : Readable,
    };

    /// <summary>Reports whether an installed file with the right content also has permissions that need no change.</summary>
    public static bool IsRight(HomeFileAccess access, bool isExecutable, UnixFileMode installed) => access switch
    {
        HomeFileAccess.OwnerOnly => installed == OwnerOnly,
        HomeFileAccess.Kept => true,
        _ => (installed & WritableByOthers) == 0 && (!isExecutable || installed.HasFlag(UnixFileMode.UserExecute)),
    };
}
