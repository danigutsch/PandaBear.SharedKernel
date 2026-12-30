using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation wsl-boot</c> command.</summary>
internal static class WslBootCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        var distribution = HyperVFirewallCommand.Distribution(isRequired: true);
        return StepCommand.Create(
            new Command("wsl-boot", "Register the scheduled task that starts a WSL distribution with Windows. apply needs an elevated terminal."),
            workingDirectory,
            [distribution],
            async (request, cancellationToken) =>
            {
                WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
                var step = request.Steps(host).WslBoot(request.ParseResult.GetRequiredValue(distribution));
                return await StepCommand.Run(step, request, host.IsElevated, cancellationToken).ConfigureAwait(false);
            });
    }
}
