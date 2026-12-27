using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Workstation;

namespace SharedKernel.Secrets;

/// <summary>Judges where an identity file lies: its path, its directory, and who can use it.</summary>
internal static class IdentityLocation
{
    /// <summary>The largest identity text read: 16 KiB, room for comments and many keys.</summary>
    public const int MaxBytes = 16 * 1024;

    /// <summary>Creates the refusal for a platform where a file has no Unix owner and mode.</summary>
    public static InvalidOperationException Unsupported() => new("Identity files can be checked and restored on Linux and macOS only.");

    /// <summary>Returns the normalized identity path.</summary>
    /// <exception cref="InvalidOperationException">The path is invalid.</exception>
    public static string Require(string path)
    {
        var identity = AgeIdentityRef.Create(path);
        return identity.IsFailure
            ? throw new InvalidOperationException(identity.ErrorDetails.Detail)
            : Path.GetFullPath(identity.Value.Path);
    }

    /// <summary>Returns the recipient that <paramref name="value"/> spells.</summary>
    /// <exception cref="InvalidOperationException">The value is not a public recipient.</exception>
    public static AgeRecipient RequireRecipient(string value)
    {
        var recipient = AgeRecipient.Create(value);
        return recipient.IsFailure ? throw new InvalidOperationException(recipient.ErrorDetails.Detail) : recipient.Value;
    }

    /// <summary>Returns the status of the entry itself, or <see langword="null"/> when nothing exists there.</summary>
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

    /// <summary>
    /// Returns why the directory of the identity cannot keep it private, or <see langword="null"/> when it can or does not exist yet: a symbolic link on
    /// the way to it, another entry in its place, another owner, or a permission for others.
    /// </summary>
    /// <exception cref="IOException">The status of a component cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static string? DirectoryProblem(string directory)
    {
        var current = Path.GetPathRoot(directory)!;
        foreach (var segment in directory[current.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Join(current, segment);
            if (Status(current)?.Type == UnixFileType.SymbolicLink)
            {
                return $"{current}: is a symbolic link";
            }
        }

        return Status(directory) switch
        {
            null => null,
            { Type: not UnixFileType.Directory } => $"{directory}: is not a directory",
            var status => AccessProblem(directory, status),
        };
    }

    /// <summary>Returns why the file at <paramref name="path"/> is missing or not private on this platform, or <see langword="null"/>. It does not read the file.</summary>
    public static string? PrivacyProblem(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return WindowsProblem(path);
            }

            return Status(path) is { } status ? FileProblem(path, status) : $"{path}: does not exist";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{path}: cannot be examined";
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? WindowsProblem(string path)
    {
        FileInfo file = new(path);
        if (!file.Exists)
        {
            return Directory.Exists(path) ? $"{path}: is not a regular file" : $"{path}: does not exist";
        }

        return WindowsAccess.Describe(file.GetAccessControl(), file.Attributes).IsClosedToOthers(WindowsAccess.CurrentAccount().Value)
            ? null
            : $"{path}: must belong to your account, must not be a link, and must give only your account, administrators, and the system access";
    }

    /// <summary>Returns why the entry at <paramref name="path"/> is not a private regular file, or <see langword="null"/> when it is one.</summary>
    [UnsupportedOSPlatform("windows")]
    public static string? FileProblem(string path, UnixFileStatus status) => status switch
    {
        { Type: UnixFileType.SymbolicLink } => $"{path}: is a symbolic link",
        { Type: not UnixFileType.RegularFile } => $"{path}: is not a regular file",
        { LinkCount: > 1 } => $"{path}: has {status.LinkCount} names (hard links); it must have one",
        _ => AccessProblem(path, status),
    };

    [UnsupportedOSPlatform("windows")]
    private static string? AccessProblem(string path, UnixFileStatus status)
    {
        if (!status.IsOwnedByCurrentUser)
        {
            return $"{path}: belongs to another user";
        }

        return status.IsOwnerOnly ? null : $"{path}: mode {Convert.ToString((int)status.Mode, 8).PadLeft(4, '0')} lets others use it";
    }
}
