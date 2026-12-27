using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The private runtime directory of the account, where files wait until root copies them.</summary>
[UnsupportedOSPlatform("windows")]
internal static class StagingDirectory
{
    /// <summary>Returns the runtime directory, which only the account can use, so nobody can exchange a file there before root reads it.</summary>
    /// <exception cref="InvalidOperationException">The directory is not set, cannot be read, or is not for the account only.</exception>
    [SupportedOSPlatform("linux")]
    public static string Require(string? runtimeDirectory) =>
        runtimeDirectory is not null && Path.IsPathFullyQualified(runtimeDirectory)
            ? RequirePrivate(Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtimeDirectory)))
            : throw new InvalidOperationException("XDG_RUNTIME_DIR must name the private runtime directory of the account, where the files are staged.");

    /// <summary>Returns the runtime directory when its text can stand in the settings of an agent, which compare paths as text.</summary>
    /// <exception cref="InvalidOperationException">The text has another form than the path itself, or the directory cannot be read or is not for the account only.</exception>
    public static string RequireExact(string runtimeDirectory) =>
        Path.IsPathFullyQualified(runtimeDirectory) && Path.GetFullPath(runtimeDirectory) == runtimeDirectory
        && !Path.EndsInDirectorySeparator(runtimeDirectory) && !RepositorySearch.IsPattern(runtimeDirectory)
            ? RequirePrivate(runtimeDirectory)
            : throw new InvalidOperationException(
                $"XDG_RUNTIME_DIR must be an absolute path without a separator at its end, an empty part, '.', '..', a control character, or one of * ? [ ] {{ }}, because it is the value of the variable {TemplateText.RuntimeDirectory}.");

    private static string RequirePrivate(string path)
    {
        var status = Status(path);
        return !status.IsOwnedByCurrentUser ? throw new InvalidOperationException("XDG_RUNTIME_DIR must belong to the account.")
            : status is { Type: UnixFileType.Directory, Mode: HomeFileModes.OwnerOnlyDirectory } ? path
            : throw new InvalidOperationException("XDG_RUNTIME_DIR must name a directory that has the permissions 0700.");
    }

    private static UnixFileStatus Status(string path)
    {
        try
        {
            if (!OperatingSystem.IsLinux())
            {
                return UnixFileStatus.ReadPath(path);
            }

            using var directory = LinuxHeldDirectory.Open(path);
            return directory.ReadStatus();
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException($"XDG_RUNTIME_DIR must name a directory that can be read: {exception.Message}", exception);
        }
    }
}
