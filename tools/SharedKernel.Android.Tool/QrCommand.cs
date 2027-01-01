using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>qr</c>.</summary>
internal static class QrCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneCommandLine host) => CommandExecution.Pair(
        "qr",
        "Draw addresses as QR codes. Reads the list from standard input.",
        "Report the images that are missing or differ.",
        "Write the images with mode 0600.",
        (command, isApply) =>
        {
            DirectoryOption directory = new("--output", workingDirectory) { Aliases = { "-o" }, Description = "The directory of the SVG images.", Required = true };
            command.Options.Add(directory);
            CommandExecution.SetAction(command, async (parseResult, output, ct) =>
            {
                var list = await CommandExecution.ReadInput("-", workingDirectory, host, QrCodeImages.MaxBytes, ct).ConfigureAwait(false);
                var pending = await QrCodeImages.Parse(list).Write(parseResult.GetRequiredValue(directory)!, isApply, ct).ConfigureAwait(false);
                foreach (var name in pending)
                {
                    await CommandExecution.WriteLines(output, (isApply ? "Wrote " : "Missing or different: ") + name).ConfigureAwait(false);
                }

                return isApply || pending.Count == 0 ? ToolExitCodes.Success : ToolExitCodes.Failed;
            });
        });
}
