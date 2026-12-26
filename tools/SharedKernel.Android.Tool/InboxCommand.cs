using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>inbox capture</c>.</summary>
internal static class InboxCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => new("inbox", "Exports of other apps that arrive in a directory of this machine.")
    {
        PhoneCommandLine.Pair(
            "capture",
            "Keep the newest export of an app in an encrypted document, without the members that the configuration omits.",
            "Report whether the document is current.",
            "Encrypt the document again when the export changed.",
            (command, isApply) => Fill(command, isApply, workingDirectory, host)),
    };

    private static void Fill(Command command, bool isApply, string workingDirectory, PhoneHost host)
    {
        RootOption root = new(workingDirectory);
        EncryptedCapture capture = new(command, isApply, workingDirectory, host);
        Option<string> name = new("--name") { Description = "The capture in the configuration.", HelpName = "name", Required = true };
        Option<string?> home = new("--home") { Description = "The directory that the directory of the capture is relative to. Defaults to the home directory.", HelpName = "path" };
        foreach (var option in (Option[])[root, name, home])
        {
            command.Options.Add(option);
        }

        Option<bool> deleteCaptured = new("--delete-captured") { Description = "Delete the captured file when the document holds its content. Without it the plain text stays. Older exports stay in any case." };
        if (isApply)
        {
            command.Options.Add(deleteCaptured);
        }

        PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
        {
            var configuration = await PhoneConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
            var settings = configuration.GetCapture(parseResult.GetRequiredValue(name));
            using var export = await AppExport.ReadLatest(PhoneOptions.FullPath(parseResult.GetValue(home), workingDirectory) ?? host.Home, settings, cancellationToken).ConfigureAwait(false);
            if (export is null)
            {
                await PhoneCommandLine.WriteLines(output, "No export has arrived.").ConfigureAwait(false);
                return ToolExitCodes.Success;
            }

            ReplaceSettings replacement = new()
            {
                File = settings.Document,
                Plaintext = export.Content,
                StateDirectory = string.Empty,
                ReceiptName = $"inbox-{settings.Name}.receipt",
                ExactRecipients = settings.ExactRecipients,
                SameAudienceFiles = settings.SameAudienceDocuments ?? [],
                Apply = isApply,
            };
            var exitCode = await capture.Store(parseResult, replacement, output, cancellationToken).ConfigureAwait(false);
            if (isApply && exitCode == ToolExitCodes.Success && parseResult.GetValue(deleteCaptured))
            {
                export.DeleteFile();
                await PhoneCommandLine.WriteLines(output, "Deleted the captured file.").ConfigureAwait(false);
            }

            return exitCode;
        });
    }
}
