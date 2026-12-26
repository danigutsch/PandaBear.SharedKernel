using System.CommandLine;
using SharedKernel.IO;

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
        accountCanRead: true,
        (request, privileged) =>
        {
            var declaration = WorkstationCommandLine.Required(request.Configuration.SshListener, "sshListener");

            // WHY: The keys that decide whether the server listens are those of the account that runs the command.
            return declaration.Account == host.Account
                ? new SshListenerStep(
                    declaration, FilePaths.ResolveLinks(request.Root), WorkstationCommandLine.Home(host), host.RuntimeDirectory, host.Observer, privileged)
                {
                    SystemRoot = host.SystemRoot,
                }
                : throw new InvalidOperationException("sshListener.account must be the account that runs the command.");
        });
}
