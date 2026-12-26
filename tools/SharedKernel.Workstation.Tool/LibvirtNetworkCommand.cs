using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation libvirt-network</c> command.</summary>
internal static class LibvirtNetworkCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => SudoStepCommand.Create(
        new Command("libvirt-network", "Stop the declared libvirt networks and their autostart while libvirt has no guests. Keeps their definitions."),
        workingDirectory,
        host,
        accountCanRead: true,
        (request, privileged) => new LibvirtNetworksStep(WorkstationCommandLine.Required(request.Configuration.LibvirtNetworks, "libvirtNetworks"), privileged)
        {
            SystemRoot = host.SystemRoot,
        });
}
