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
            accountCanRead: true,
            (request, privileged) => new AccountStep(
                WorkstationCommandLine.Required(request.Configuration.Account, "account"), host.Observer, privileged)
            {
                SystemRoot = host.SystemRoot,
            }),
        SystemFilesCommand.Create(workingDirectory, host),
        SudoStepCommand.Create(
            new Command("systemd-dropins", "Install drop-in files with limits for units of the system manager as root."),
            workingDirectory,
            host,
            accountCanRead: true,
            (request, privileged) => new SystemdDropInsStep(
                WorkstationCommandLine.Required(request.Configuration.SystemdDropIns, "systemdDropIns"), host.RuntimeDirectory, host.Observer, privileged)
            {
                SystemRoot = host.SystemRoot,
            }),
        SudoStepCommand.Create(
            new Command("marker-files", "Create empty files whose presence is a setting as root."),
            workingDirectory,
            host,
            accountCanRead: true,
            (request, privileged) => new MarkerFilesStep(
                WorkstationCommandLine.Required(request.Configuration.MarkerFiles, "markerFiles"), host.RuntimeDirectory, host.Observer, privileged)
            {
                SystemRoot = host.SystemRoot,
            }),
        SudoStepCommand.Create(
            new Command("cpu-packages", "Install the microcode package for the processor of a physical host as root."),
            workingDirectory,
            host,
            accountCanRead: true,
            (request, privileged) => new CpuPackagesStep(
                WorkstationCommandLine.Required(request.Configuration.CpuPackages, "cpuPackages"), host.Observer, privileged)
            {
                SystemRoot = host.SystemRoot,
            },
            new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" }),
    ];

    private static Command Dconf(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("dconf", "Set the declared dconf keys of your account."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var declaration = WorkstationCommandLine.Required(request.Configuration.Dconf, "dconf");
            WorkstationCommandLine.RequireAccount(host);
            DconfStep step = new(declaration, request.Apply ? host.Changer : host.Observer) { SystemRoot = host.SystemRoot };
            return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        },

        // WHY: A dconf key can hold a program that the session starts, so another account must not be able to choose the values.
        TrustedConfiguration.Read);
}
