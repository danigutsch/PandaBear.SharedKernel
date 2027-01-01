using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>restore-proof</c>.</summary>
internal static class RestoreProofCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsCommandLine host)
    {
        RootOption root = new(workingDirectory);
        Argument<string> name = new("name") { Description = "The declared source, or with --fleet the machine of the inventory." };
        Option<bool> fleet = new("--fleet") { Description = "Restore from the backup of a machine of the inventory, with the passwords of the vault." };
        Option<string?> snapshot = new("--snapshot") { Description = "The full ID of the snapshot to restore. Defaults to the latest." };
        Option<string?> target = new("--target")
        {
            Description = "The absolute path of a new or empty private directory that keeps the restored files, also secrets, until you delete it.",
        };
        Option<bool> keep = new("--keep") { Description = "Keep the temporary directory with the restored files, also secrets, until you delete it. Not with --target." };
        Command command = new("restore-proof", "Restore the declared files of a snapshot into a private directory, compare them, and remove the directory unless it is to be kept.")
        {
            name, root, fleet, snapshot, target, keep,
        };
        CheckOptions options = new(command, fleet);
        CheckCommandRun check = new(root, host, options);
        command.SetAction(async (parseResult, ct) => await check.Run(
            parseResult,
            parseResult.GetValue(fleet),
            ct,
            parseResult.GetRequiredValue(name),
            parseResult.GetValue(snapshot),
            new RestoreOutput
            {
                Target = parseResult.GetValue(target),
                KeepsTemporaryFiles = parseResult.GetValue(keep),
                OnKept = async directory => await CommandExecution.WriteLines(
                    parseResult.InvocationConfiguration.Output,
                    $"{"kept",-7}  {directory}  The directory holds restored files, also secrets. Delete it when you are done.").ConfigureAwait(false),
            }).ConfigureAwait(false));
        return command;
    }
}
