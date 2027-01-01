using System.Diagnostics;

namespace SharedKernel.Processes;

/// <summary>Starts a program that goes on after the program and the shell that started it have ended.</summary>
public static class DetachedProcess
{
    /// <summary>Starts a program in a session of its own with <c>setsid --fork</c> and does not wait for it.</summary>
    /// <param name="command">The absolute path of the program and its arguments, such as those of <see cref="CurrentProgram.Command(string)"/>.</param>
    /// <param name="workingDirectory">The directory that the program starts in.</param>
    /// <returns>The process id of the <c>setsid</c> that started the program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No absolute <c>PATH</c> directory contains <c>setsid</c>, or it fails.</exception>
    public static int Start(IEnumerable<string> command, string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(command);
        var setsid = PathExecutableResolver.Default.Find("setsid")
            ?? throw new InvalidOperationException("A detached start needs the setsid program, which was not found in an absolute PATH directory. Run the command in the foreground, or under a service manager.");
        var start = new ProcessStartInfo(setsid, ["--fork", .. command]) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDirectory };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("setsid could not be started.");
        process.WaitForExit();
        return process.ExitCode == 0 ? process.Id : throw new InvalidOperationException("setsid could not start the program.");
    }
}
