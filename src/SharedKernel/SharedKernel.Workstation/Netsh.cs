using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Runs <c>netsh</c> of the system directory.</summary>
internal static class Netsh
{
    /// <summary>Runs a command and returns what it printed.</summary>
    /// <param name="runner">Runs the program. A write needs an elevated process.</param>
    /// <param name="action">What the command does, for the message of a failure.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException"><c>netsh</c> failed.</exception>
    public static async Task<string> Run(IProcessRunner runner, string action, string[] arguments, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(Path.Join(Environment.SystemDirectory, "netsh.exe"), arguments);
        startInfo.WorkingDirectory = Environment.SystemDirectory;
        var output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);

        // WHY: netsh prints its errors to the standard output.
        return output.ExitCode == 0
            ? output.StandardOutput
            : throw HostProgram.Failed(action, new ProcessOutput(output.ExitCode, string.Empty, output.StandardError + "\n" + output.StandardOutput));
    }
}
