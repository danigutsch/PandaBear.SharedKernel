using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Runs programs of the host from fixed paths and describes their failures.</summary>
internal static class HostProgram
{
    private const int MaxDetailLength = 200;

    /// <summary>
    /// Describes a program that runs without a shell, with redirected streams and an empty standard input, in the <c>C</c> locale, and
    /// without the forge tokens of the caller.
    /// </summary>
    public static ProcessStartInfo StartInfo(string executable, params string[] arguments)
    {
        ProcessStartInfo startInfo = new(executable, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        startInfo.Environment["LC_ALL"] = "C";
        startInfo.Environment.Remove("LANGUAGE");
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        return startInfo;
    }

    /// <summary>Runs a program that must succeed and returns its standard output.</summary>
    /// <param name="runner">Runs the program.</param>
    /// <param name="startInfo">The program.</param>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program did not start or exited with a non-zero code.</exception>
    public static async Task<string> Output(IProcessRunner runner, ProcessStartInfo startInfo, string action, CancellationToken cancellationToken)
    {
        var output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 ? output.StandardOutput : throw Failed(action, output);
    }

    /// <summary>Creates the error of a program that exited with a non-zero code, with the first line of its error output.</summary>
    public static InvalidOperationException Failed(string action, ProcessOutput output)
    {
        var line = output.StandardError.Split('\n').Select(static text => text.Trim()).FirstOrDefault(static text => text.Length > 0);
        var detail = line is null
            ? string.Empty
            : " " + string.Concat(line.Take(MaxDetailLength).Select(static character => char.IsControl(character) ? ' ' : character));
        return new InvalidOperationException($"{action} failed with exit code {output.ExitCode}.{detail}");
    }

    /// <summary>Splits an output into its lines without surrounding white space and without the empty ones.</summary>
    public static string[] Lines(string output) => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
