using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation power</c> command.</summary>
internal static class PowerCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("power", "Set the standby and hibernate timeouts of the active Windows power scheme on mains power. apply needs an elevated terminal."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            var declaration = WorkstationCommandLine.Required(request.Configuration.AcPower, "acPower");
            AcPowerStep step = new(declaration, host.OpenPowerStore(declaration.MarkerKey));
            return await StepCommand.Run(step, request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        },
        host.IsElevated ? TrustedConfiguration.Read : null);
}
