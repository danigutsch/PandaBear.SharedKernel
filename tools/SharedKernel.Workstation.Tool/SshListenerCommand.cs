using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation ssh-listener</c> command.</summary>
internal static class SshListenerCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => SudoStepCommand.Create(
        new Command("ssh-listener", "Let the installed OpenSSH server listen on the declared port while this account has an authorized key, and turn it off otherwise."),
        workingDirectory,
        host,
        static steps => steps.SshListener());
}
