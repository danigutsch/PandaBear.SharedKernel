using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The commands that change files of the home directory.</summary>
internal static class HomeCommands
{
    /// <summary>Creates the commands.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command[] Create(string workingDirectory, WorkstationCommandLine host) =>
    [
        HomeFilesCommand.Create(workingDirectory, host.Workstation),
        PrivateFilesCommand.Create(workingDirectory, host),
        GitCredentialsCommand.Create(workingDirectory, host),
        GitKeyringCommand.Create(host),
        GitTokenFileCommand.Create(host),
        SshClientCommand.Create(workingDirectory, host),
        AuthorizedKeysCommand.Create(workingDirectory, host),
    ];
}
