using System.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation ssh-client</c> command.</summary>
internal static class SshClientCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationCommandLine host) => StepCommand.Create(
        new Command("ssh-client", "Give the SSH client the hosts of the JSON document on standard input, with pinned host keys. Keeps the user's own configuration."),
        workingDirectory,
        [],
        async (configuration, request, ct) =>
        {
            CommandExecution.RequirePlatform(!host.Workstation.IsWindows, "Linux or macOS");
            var declaration = CommandExecution.Required(configuration.SshClient, "sshClient");
            var hosts = await ProtectedInput.Read(host.OpenInput, host.InputLimit, SshHost.ParseDocument, ct).ConfigureAwait(false);
            SshClientStep step = new(declaration, hosts, host.Workstation.RequireHome());
            return await StepCommand.Run(step, request, mayElevate: false, ct).ConfigureAwait(false);
        });
}
