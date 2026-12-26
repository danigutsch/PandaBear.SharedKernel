using System.CommandLine;
using System.Security.Cryptography;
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
        EncryptedCapture capture = new(command, workingDirectory, host);
        Option<string> name = new("--name") { Description = "The capture in the configuration.", HelpName = "name", Required = true };
        Option<string?> home = new("--home") { Description = "The directory that the directory of the capture is relative to. Defaults to the home directory.", HelpName = "path" };
        foreach (var option in (Option[])[root, name, home])
        {
            command.Options.Add(option);
        }

        PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
        {
            var configuration = await PhoneConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
            var settings = configuration.GetCapture(parseResult.GetRequiredValue(name));
            var content = await AppExport.ReadLatest(PhoneOptions.FullPath(parseResult.GetValue(home), workingDirectory) ?? host.Home, settings, cancellationToken).ConfigureAwait(false);
            if (content is null)
            {
                await PhoneCommandLine.WriteLines(output, "No export has arrived.").ConfigureAwait(false);
                return ToolExitCodes.Success;
            }

            try
            {
                ReplaceSettings replacement = new()
                {
                    File = settings.Document,
                    Plaintext = content,
                    StateDirectory = string.Empty,
                    ReceiptName = $"inbox-{settings.Name}.receipt",
                    ExactRecipients = settings.ExactRecipients,
                    SameAudienceFiles = settings.SameAudienceDocuments ?? [],
                    Apply = isApply,
                };
                return await capture.Store(parseResult, replacement, output, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(content);
            }
        });
    }
}
