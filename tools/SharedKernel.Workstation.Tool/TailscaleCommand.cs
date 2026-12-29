using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation tailscale</c> command.</summary>
internal static class TailscaleCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("tailscale", "Keep Tailscale of Windows connected while nobody is signed in."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            return await StepCommand.Run(request.Steps(host).Tailscale(), request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        });
}
