using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation ufw</c> command.</summary>
internal static class UfwCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => SudoStepCommand.Create(
        new Command("ufw", "Add the declared ufw rules, and enable ufw after them. Keeps every other rule."),
        workingDirectory,
        host,
        accountCanRead: false,
        (request, privileged) => new UfwStep(WorkstationCommandLine.Required(request.Configuration.Ufw, "ufw"), privileged)
        {
            SystemRoot = host.SystemRoot,
        });
}
