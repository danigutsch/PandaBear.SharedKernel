using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The commands for the desktop settings and the login of the account, for the local network, for settings of the system, for its guest, and for another machine.</summary>
internal static class HostCommands
{
    /// <summary>Creates the commands.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="toolHost">The host.</param>
    public static Command[] Create(string workingDirectory, WorkstationCommandLine toolHost) =>
        [.. Steps(workingDirectory, toolHost.Workstation), GuestVmCommand.Create(workingDirectory, toolHost), RemoteCommand.Create(workingDirectory, toolHost.Workstation)];

    private static Command[] Steps(string workingDirectory, WorkstationHost host) =>
    [
        LanRouteCommand.Create(workingDirectory, host),
        LoopbackOrderCommand.Create(workingDirectory, host),
        DynamicPortsCommand.Create(workingDirectory, host),
        TailscaleCommand.Create(workingDirectory, host),
        FontsCommand.Create(workingDirectory, host),
        WslBootCommand.Create(workingDirectory, host),
        Dconf(workingDirectory, host),
        SudoStepCommand.Create(
            new Command("account", "Set the login shell of your account and add it to groups as root."),
            workingDirectory,
            host,
            static steps => steps.Account()),
        SystemFilesCommand.Create(workingDirectory, host),
        SudoStepCommand.Create(
            new Command("systemd-dropins", "Install drop-in files with limits for units of the system manager as root."),
            workingDirectory,
            host,
            static steps => steps.SystemdDropIns()),
        SudoStepCommand.Create(
            new Command("marker-files", "Create empty files whose presence is a setting as root."),
            workingDirectory,
            host,
            static steps => steps.MarkerFiles()),
        SudoStepCommand.Create(
            new Command("cpu-packages", "Install the microcode package for the processor of a physical host as root."),
            workingDirectory,
            host,
            static steps => steps.CpuPackages(),
            new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" }),
    ];

    private static Command Dconf(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("dconf", "Set the declared dconf keys of your account."),
        workingDirectory,
        [],
        async (configuration, request, ct) =>
        {
            CommandExecution.RequirePlatform(host.IsLinux, "Linux");
            return await StepCommand.Run(request.Steps(configuration, host).Dconf(), request, mayElevate: false, ct).ConfigureAwait(false);
        });
}
