using System.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation system-files</c> command.</summary>
internal static class SystemFilesCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => SudoStepCommand.Create(
        new Command("system-files", "Install the declared files below /etc as root."),
        workingDirectory,
        host,
        accountCanRead: true,
        (request, privileged) => new SystemFilesStep(
            WorkstationCommandLine.Required(request.Configuration.SystemFiles, "systemFiles"),
            FilePaths.ResolveLinks(request.Root),
            host.RuntimeDirectory,
            host.Observer,
            privileged)
        {
            SystemRoot = host.SystemRoot,
        });
}
