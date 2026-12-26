using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks the runtime directory of an account, in which the agent of the vault has its socket.</summary>
[SupportedOSPlatform("linux")]
internal static class RuntimeDirectory
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>
    /// Returns the path when it is an absolute path of a directory, and not of a link, that belongs to the account and has mode 0700, or else
    /// <see langword="null"/>. In another directory another account could put its own socket in place.
    /// </summary>
    public static string? Trusted(string? path)
    {
        if (path is null || !Path.IsPathFullyQualified(path) || path.Any(char.IsControl))
        {
            return null;
        }

        try
        {
            var status = UnixFileStatus.ReadPath(Path.TrimEndingDirectorySeparator(path));
            return status.Type == UnixFileType.Directory && status.Mode == Private && status.IsOwnedByCurrentUser ? path : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
