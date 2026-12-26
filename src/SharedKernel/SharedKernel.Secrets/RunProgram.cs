using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>Judges whether a file may receive a decrypted value.</summary>
internal static class RunProgram
{
    private const string NotRegular = "The program is not a regular file.";

    /// <summary>Returns why the program is not started, with the exit code for it, or <see langword="null"/>. Links are resolved first.</summary>
    /// <exception cref="IOException">The status of the file cannot be read.</exception>
    public static (int ExitCode, string Message)? Problem(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return (RunExitCodes.NotStarted, "The program must be an absolute path.");
        }

        var file = FilePaths.ResolveLinks(path);
        if (!Path.Exists(file))
        {
            return (RunExitCodes.NotFound, "The program does not exist.");
        }

        if (OperatingSystem.IsWindows())
        {
            return File.Exists(file) ? null : (RunExitCodes.CannotStart, NotRegular);
        }

        const UnixFileMode othersWrite = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
        const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        return UnixFileStatus.ReadPath(file) switch
        {
            { Type: not UnixFileType.RegularFile } => (RunExitCodes.CannotStart, NotRegular),
            var status when (status.Mode & othersWrite) != 0 => (RunExitCodes.NotStarted, "The program is a file that others can change: group or others may write it."),
            var status when (status.Mode & execute) == 0 => (RunExitCodes.CannotStart, "The program has no execute permission."),
            _ => null,
        };
    }
}
