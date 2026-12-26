namespace SharedKernel.Workstation;

/// <summary>Creates and checks the private files of an engine identity with the access rules of one operating system.</summary>
internal abstract class EngineFileAccess
{
    /// <summary>The largest file that is read, in bytes.</summary>
    private const int MaxFileBytes = 64 * 1024;

    /// <summary>Returns the rules of this operating system.</summary>
    /// <exception cref="InvalidOperationException">The operating system is neither Linux nor Windows.</exception>
    public static EngineFileAccess Current() =>
        OperatingSystem.IsLinux() ? new LinuxEngineFileAccess()
        : OperatingSystem.IsWindows() ? new WindowsEngineFileAccess()
        : throw new InvalidOperationException("An engine identity needs Linux or Windows.");

    /// <summary>
    /// Checks that no other account can replace what is below a directory on the way to the identity, and returns whether other accounts
    /// cannot even enter it, so that the permissions further down do not matter.
    /// </summary>
    /// <param name="path">The directory.</param>
    /// <param name="isEnclosed">Whether a directory above it already keeps other accounts out.</param>
    /// <exception cref="InvalidOperationException">Another account could change the directory, or it is a link.</exception>
    public abstract bool CheckAncestor(string path, bool isEnclosed);

    /// <summary>Creates a directory that only the account can use.</summary>
    public abstract void CreateDirectory(string path);

    /// <summary>Checks that a directory is private to the account and not a link.</summary>
    /// <exception cref="InvalidOperationException">It is not.</exception>
    public abstract void RequireDirectory(string path);

    /// <summary>Opens or creates a file that only the account can use, without sharing it.</summary>
    /// <exception cref="InvalidOperationException">An existing file is not private to the account.</exception>
    /// <exception cref="IOException">The file cannot be opened, for example because another run has it open.</exception>
    public abstract FileStream OpenPrivate(string path, FileMode mode);

    /// <summary>Reads a file of the account.</summary>
    /// <param name="path">The file.</param>
    /// <param name="isPublic">Whether other accounts may read it.</param>
    /// <returns>The content, which the caller clears when it is secret, or <see langword="null"/> when nothing has the name.</returns>
    /// <exception cref="InvalidOperationException">The file is a link, belongs to another account, is not private, or is too large.</exception>
    public byte[]? Read(string path, bool isPublic)
    {
        if (!Path.Exists(path) && new FileInfo(path).LinkTarget is null)
        {
            return null;
        }

        using var stream = OpenForReading(path, isPublic);
        if (stream.Length > MaxFileBytes)
        {
            throw new InvalidOperationException($"{Path.GetFileName(path)} is larger than 64 KiB.");
        }

        var content = new byte[(int)stream.Length];
        stream.ReadExactly(content);
        return content;
    }

    /// <summary>Opens a file and checks the open file, so that it cannot be exchanged between the check and the read.</summary>
    protected abstract FileStream OpenForReading(string path, bool isPublic);

    /// <summary>Creates the error of an entry with the wrong type, owner, or permissions.</summary>
    protected static InvalidOperationException NotPrivate(string path) =>
        new($"{path} must belong to the account, must not be a link, and must give no other account access. Check it, then remove it or correct its permissions.");
}
