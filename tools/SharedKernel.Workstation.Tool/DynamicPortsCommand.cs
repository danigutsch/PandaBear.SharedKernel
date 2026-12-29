using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation dynamic-ports</c> command.</summary>
internal static class DynamicPortsCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("dynamic-ports", "Set the TCP ports that Windows gives to outgoing connections. apply needs an elevated terminal."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            return await StepCommand.Run(request.Steps(host).DynamicPorts(), request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        });
}
