using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation loopback-order</c> command.</summary>
internal static class LoopbackOrderCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("loopback-order", "Make Windows prefer 127.0.0.1 to ::1 for localhost. apply needs an elevated terminal."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            return await StepCommand.Run(request.Steps(host).LoopbackOrder(), request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        });
}
