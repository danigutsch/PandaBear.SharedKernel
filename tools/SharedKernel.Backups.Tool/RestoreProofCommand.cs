using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>restore-proof</c>.</summary>
internal static class RestoreProofCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Argument<string> name = new("name") { Description = "The declared source, or with --fleet the machine of the inventory." };
        Option<bool> fleet = new("--fleet") { Description = "Restore from the backup of a machine of the encrypted inventory." };
        Option<string?> snapshot = new("--snapshot") { Description = "The full ID of the snapshot to restore. Defaults to the latest." };
        Command command = new("restore-proof", "Restore the declared files of a snapshot into a new private directory, compare them, and remove the directory.")
        {
            name, root, fleet, snapshot,
        };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Check(
            parseResult,
            root,
            host,
            new CheckRequest(parseResult.GetValue(fleet), parseResult.GetRequiredValue(name), parseResult.GetValue(snapshot)),
            cancellationToken).ConfigureAwait(false));
        return command;
    }
}
