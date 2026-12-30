using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Reads the WSL distributions of a Windows account.</summary>
internal static class WslDistributions
{
    /// <summary>Checks that a distribution is registered for the account that runs the process, and returns its registered spelling.</summary>
    /// <exception cref="InvalidOperationException">It is not, or <c>wsl.exe</c> failed.</exception>
    public static async Task<string> Require(IProcessRunner runner, string distribution, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(Path.Join(Environment.SystemDirectory, "wsl.exe"), "--list", "--quiet");
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.Environment["WSL_UTF8"] = "1";
        var registered = HostProgram.Lines(await HostProgram.Output(runner, startInfo, "wsl --list", cancellationToken).ConfigureAwait(false));
        return Array.Find(registered, name => name.Equals(distribution, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"The WSL distribution {distribution} is not registered for this account.");
    }
}
