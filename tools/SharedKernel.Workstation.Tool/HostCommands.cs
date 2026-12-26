using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The commands for the desktop settings and the login of the account, and for settings of the system.</summary>
internal static class HostCommands
{
    /// <summary>Creates the commands.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command[] Create(string workingDirectory, WorkstationHost host) =>
    [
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
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            return await StepCommand.Run(request.Steps(host).Dconf(), request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        });
}
