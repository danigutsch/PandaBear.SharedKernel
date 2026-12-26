using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>qr</c>.</summary>
internal static class QrCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => PhoneCommandLine.Pair(
        "qr",
        "Draw addresses as QR codes. Reads the list from standard input.",
        "Report the images that are missing or differ.",
        "Write the images with mode 0600.",
        (command, isApply) =>
        {
            Option<string> directory = new("--output", "-o") { Description = "The directory of the SVG images.", HelpName = "path", Required = true };
            command.Options.Add(directory);
            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var list = await PhoneCommandLine.ReadInput("-", workingDirectory, host, QrCodeImages.MaxBytes, cancellationToken).ConfigureAwait(false);
                var pending = await QrCodeImages.Parse(list).Write(Path.GetFullPath(parseResult.GetRequiredValue(directory), workingDirectory), isApply, cancellationToken).ConfigureAwait(false);
                foreach (var name in pending)
                {
                    await PhoneCommandLine.WriteLines(output, (isApply ? "Wrote " : "Missing or different: ") + name).ConfigureAwait(false);
                }

                return isApply || pending.Count == 0 ? ToolExitCodes.Success : ToolExitCodes.Failed;
            });
        });
}
