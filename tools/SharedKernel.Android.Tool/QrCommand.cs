using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Tool;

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
            DirectoryOption directory = new("--output", workingDirectory) { Aliases = { "-o" }, Description = "The directory of the SVG images.", Required = true };
            command.Options.Add(directory);
            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var list = await PhoneCommandLine.ReadInput("-", workingDirectory, host, QrCodeImages.MaxBytes, cancellationToken).ConfigureAwait(false);
                var pending = await QrCodeImages.Parse(list).Write(parseResult.GetRequiredValue(directory)!, isApply, cancellationToken).ConfigureAwait(false);
                foreach (var name in pending)
                {
                    await PhoneCommandLine.WriteLines(output, (isApply ? "Wrote " : "Missing or different: ") + name).ConfigureAwait(false);
                }

                return isApply || pending.Count == 0 ? ToolExitCodes.Success : ToolExitCodes.Failed;
            });
        });
}
