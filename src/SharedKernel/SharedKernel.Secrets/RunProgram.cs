using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Workstation;

namespace SharedKernel.Secrets;

/// <summary>
/// Judges whether a file may receive a decrypted value. On Unix only root or the running account may be able to change the file, and to exchange it or a link
/// that leads to it. The check is by path at one moment, so it is made again directly before the start.
/// </summary>
internal static class RunProgram
{
    private const int MaxLinks = 40;
    private const string NotRegular = "The program is not a regular file.";
    private const string Missing = "The program does not exist.";
    private const string Use = "The program receives a decrypted value";

    /// <summary>Returns why the program is not started, with the exit code for it, or <see langword="null"/>. Links are followed.</summary>
    /// <exception cref="IOException">The status of the file cannot be read.</exception>
    public static (int ExitCode, string Message)? Problem(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return (RunExitCodes.NotStarted, "The program must be an absolute path.");
        }

        // WHY: The kernel follows a link before it applies "..", so such a path can name another file than its text says.
        if (Path.GetFullPath(path) != path)
        {
            return (RunExitCodes.NotStarted, "The path of the program must not hold '.', '..' or repeated separators.");
        }

        if (OperatingSystem.IsWindows())
        {
            var file = FilePaths.ResolveLinks(path);
            return File.Exists(file) ? null : Directory.Exists(file) ? (RunExitCodes.CannotStart, NotRegular) : (RunExitCodes.NotFound, Missing);
        }

        try
        {
            return FileProblem(Follow(path));
        }
        catch (InvalidOperationException exception)
        {
            return (RunExitCodes.NotStarted, exception.Message);
        }
        catch (FileNotFoundException)
        {
            return (RunExitCodes.NotFound, Missing);
        }
    }

    /// <summary>Decides whether only the running account or root can change the file.</summary>
    /// <param name="isOwned">Whether it belongs to the running account.</param>
    /// <param name="owner">The number of the account that owns it.</param>
    /// <param name="mode">Its permissions.</param>
    [UnsupportedOSPlatform("windows")]
    internal static bool IsTrusted(bool isOwned, uint owner, UnixFileMode mode)
    {
        const uint root = 0;
        return TrustedStatus.IsTrustedAncestor(isOwned || owner == root, mode, ownsRoot: false);
    }

    [UnsupportedOSPlatform("windows")]
    private static (int ExitCode, string Message)? FileProblem(string file)
    {
        const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        var status = UnixFileStatus.ReadPath(file);
        if (status.Type != UnixFileType.RegularFile)
        {
            return (RunExitCodes.CannotStart, NotRegular);
        }

        if (!IsTrusted(status.IsOwnedByCurrentUser, status.Owner, status.Mode))
        {
            return (RunExitCodes.NotStarted, "The program is a file that others can change: it must belong to you or root, and neither its group nor others may write to it.");
        }

        RequireDirectories(file, status);
        return (status.Mode & execute) == 0 ? (RunExitCodes.CannotStart, "The program has no execute permission.") : null;
    }

    /// <summary>Returns the file behind every link of a path. Whoever can exchange a link decides what starts, so the directories of each link are judged too.</summary>
    /// <exception cref="InvalidOperationException">Another account can exchange a link, or a target is not plain.</exception>
    /// <exception cref="FileNotFoundException">A part of the path does not exist.</exception>
    [UnsupportedOSPlatform("windows")]
    private static string Follow(string path)
    {
        for (var count = 0; count < MaxLinks; count++)
        {
            if (FirstLink(path) is not { } link)
            {
                return path;
            }

            RequireDirectories(link, UnixFileStatus.ReadPath(link));
            var target = new FileInfo(link).LinkTarget ?? throw new InvalidOperationException("A link to the program changed during its check.");
            if (target.Split('/').SkipWhile(static part => part == "..").Contains(".."))
            {
                throw new InvalidOperationException("A link to the program has a target with '..' after a name.");
            }

            path = Path.GetFullPath(target + path[link.Length..], Path.GetDirectoryName(link)!);
        }

        throw new InvalidOperationException("The path of the program holds more than 40 symbolic links.");
    }

    [UnsupportedOSPlatform("windows")]
    private static string? FirstLink(string path)
    {
        for (var end = 1; end <= path.Length; end++)
        {
            if ((end == path.Length || path[end] == '/') && UnixFileStatus.ReadPath(path[..end]).Type == UnixFileType.SymbolicLink)
            {
                return path[..end];
            }
        }

        return null;
    }

    [UnsupportedOSPlatform("windows")]
    private static void RequireDirectories(string path, UnixFileStatus status)
    {
        try
        {
            TrustedStatus.RequireAncestors(path, status.IsOwnedByCurrentUser, Use);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                $"{Use}, but another account can change a directory above the program or above a link to it: {Path.GetDirectoryName(path)}, or one that holds it.", exception);
        }
    }
}
