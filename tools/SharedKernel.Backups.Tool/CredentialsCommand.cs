using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>credentials plan</c> and <c>credentials apply</c>.</summary>
internal static class CredentialsCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host) =>
        new("credentials", "The credential file of the scheduled backup of this Windows machine.")
        {
            Create("plan", "Show whether the credential file differs from the passwords of the vault. Changes nothing.", isApply: false, workingDirectory, host),
            Create("apply", "Write the credential file with the passwords of the vault, if it differs.", isApply: true, workingDirectory, host),
        };

    private static Command Create(string name, string description, bool isApply, string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Command command = new(name, description) { root };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var configuration = await BackupsConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var declaration = configuration.WindowsTask ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no windowsTask section.");
                return await BackupsCommandLine.Report(output, await host.RunCredentials(declaration, isApply, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            }).ConfigureAwait(false));
        return command;
    }
}
