using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Workstation;
using SharedKernel.Workstation.Tool;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>report</c>.</summary>
internal static class ReportCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Option<bool> notify = new("--notify")
        {
            Description = "Send the problem to the address and with the secret of the JSON document on standard input, which is read also when there is no problem.",
        };
        Command command = new("report", "Check that the declared backup report is recent and of a complete backup. Changes nothing.") { root, notify };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var configuration = await BackupsConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var declared = configuration.Report ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no report section.");

                // WHY: The secret is read first, so a missing or malformed one is found also while the backup is healthy.
                var notifier = parseResult.GetValue(notify)
                    ? new HttpNotifier(
                        await ProtectedInput.Read(
                            host.OpenInput,
                            host.InputLimit,
                            json => NotificationRecipient.ParseDocument(json, declared.NotifyAddress, declared.NotifyUser, "report.notifyAddress"),
                            cancellationToken).ConfigureAwait(false),
                        host.NotificationHandler)
                    : null;
                var problem = await BackupReportCheck.Run(declared.Path, declared.MaxAgeDays ?? configuration.MaxAgeDays, host.Checks.Time, cancellationToken)
                    .ConfigureAwait(false);
                await BackupsCommandLine.WriteLines(output, $"backup-report: {problem ?? "no problem"}").ConfigureAwait(false);
                if (problem is null)
                {
                    return ToolExitCodes.Success;
                }

                if (notifier is not null)
                {
                    try
                    {
                        await notifier.Send([problem], cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException exception)
                    {
                        // WHY: The problem itself is known and decides the exit code.
                        await BackupsCommandLine.WriteLines(parseResult.InvocationConfiguration.Error, exception.Message).ConfigureAwait(false);
                    }
                }

                return ToolExitCodes.Failed;
            }).ConfigureAwait(false));
        return command;
    }
}
