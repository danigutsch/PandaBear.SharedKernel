namespace SharedKernel.Workstation;

/// <summary>Creates and checks private files with the access rules of one operating system.</summary>
internal abstract class EngineFileAccess
{
    /// <summary>Returns the rules of this operating system.</summary>
    /// <exception cref="InvalidOperationException">The operating system is neither Linux nor Windows.</exception>
    public static EngineFileAccess Current() =>
        OperatingSystem.IsLinux() ? new LinuxEngineFileAccess()
        : OperatingSystem.IsWindows() ? new WindowsEngineFileAccess()
        : throw new InvalidOperationException("The check of a private file needs Linux or Windows.");

    /// <summary>
    /// Checks that no other account can replace what is below a directory on the way to the file, and returns whether other accounts
    /// cannot even enter it, so that the permissions further down do not matter.
    /// </summary>
    /// <param name="path">The directory.</param>
    /// <param name="isEnclosed">Whether a directory above it already keeps other accounts out.</param>
    /// <exception cref="InvalidOperationException">Another account could change the directory, or it is a link.</exception>
    public abstract bool CheckAncestor(string path, bool isEnclosed);

    /// <summary>Creates a directory that only the account can use.</summary>
    /// <exception cref="InvalidOperationException">The new directory is not private to the account.</exception>
    public abstract void CreateDirectory(string path);

    /// <summary>Opens or creates a file that only the account can use, without sharing it.</summary>
    /// <exception cref="InvalidOperationException">An existing file is not private to the account.</exception>
    /// <exception cref="IOException">The file cannot be opened, for example because another run has it open.</exception>
    public abstract FileStream OpenPrivate(string path, FileMode mode);

    /// <summary>Creates the error of an entry with the wrong type, owner, or permissions.</summary>
    protected static InvalidOperationException NotPrivate(string path) =>
        new($"{path} must belong to the account, must not be a link, and must give no other account access. Check it, then remove it or correct its permissions.");
}
