using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The root of the <c>workstation</c> command tree.</summary>
internal sealed class WorkstationRootCommand : RootCommand
{
    /// <summary>Creates the command with its subcommands.</summary>
    /// <param name="workingDirectory">The absolute directory that the roots are resolved from.</param>
    /// <param name="host">What the commands use of the process.</param>
    public WorkstationRootCommand(string workingDirectory, WorkstationCommandLine host)
        : base("Converges the parts of a workstation that .config/sharedkernel-workstation.json declares. plan reports what differs and changes nothing; apply changes the host.")
    {
        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        Directives.Add(new DiagramDirective());
        Subcommands.Add(ConvergeCommand.Create(workingDirectory, host));
        Subcommands.Add(UnitsCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(PowerCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(HyperVFirewallCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(UfwCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(LibvirtNetworkCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(PodmanCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(GitHubCliBridgeCommand.Create(workingDirectory, host));
        foreach (var command in HomeCommands.Create(workingDirectory, host))
        {
            Subcommands.Add(command);
        }

        Subcommands.Add(SshListenerCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(EngineCommand.Create(workingDirectory, host.Workstation));
        Subcommands.Add(WslCommand.Create(workingDirectory, host));
        foreach (var command in HostCommands.Create(workingDirectory, host))
        {
            Subcommands.Add(command);
        }
    }
}
