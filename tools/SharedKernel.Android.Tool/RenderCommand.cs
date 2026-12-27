using System.CommandLine;
using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Secrets.Tool;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>obtainium render</c>.</summary>
internal static class RenderCommand
{
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => PhoneCommandLine.Pair(
        "render",
        "Merge the app declaration with the state of the phone into a file to review. Uses no phone.",
        "Report whether the file is current.",
        "Write the file with mode 0600. It holds plain text; delete it after the delivery.",
        (command, isApply) =>
        {
            ObtainiumInputs inputs = new(command, workingDirectory, host);
            FileOption outputFile = new("--output", workingDirectory) { Aliases = { "-o" }, Description = "The file to write. An existing file is replaced.", HelpName = "file", Required = true };
            command.Options.Add(outputFile);
            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var target = parseResult.GetRequiredValue(outputFile)!;
                inputs.CheckOutput(parseResult, target);
                if (!isApply && inputs.IsEncrypted(parseResult))
                {
                    return await ObtainiumInputs.ReportNotCompared(output).ConfigureAwait(false);
                }

                var (content, undiscovered) = await inputs.Render(parseResult, cancellationToken).ConfigureAwait(false);
                try
                {
                    if (undiscovered > 0 && !inputs.IsLinks(parseResult))
                    {
                        await PhoneCommandLine.WriteLines(output, string.Create(CultureInfo.InvariantCulture, $"{undiscovered} declared apps are unknown to the phone and are not in the import. Use --kind links to add them.")).ConfigureAwait(false);
                    }

                    return await Write(target, content, isApply, output, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(content);
                }
            });
        });

    private static async Task<int> Write(string target, byte[] content, bool isApply, TextWriter output, CancellationToken cancellationToken)
    {
        if (await IsCurrent(target, content, cancellationToken).ConfigureAwait(false))
        {
            await PhoneCommandLine.WriteLines(output, "The rendered file is current.").ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        if (!isApply)
        {
            await PhoneCommandLine.WriteLines(output, "The rendered file is missing or differs.").ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }

        SecureFile.WriteAllBytes(target, content, overwrite: true, cancellationToken);
        await PhoneCommandLine.WriteLines(output, "Wrote the rendered file. Review it before the delivery.").ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private static async Task<bool> IsCurrent(string path, byte[] content, CancellationToken cancellationToken)
    {
        if (!File.Exists(path) || (!OperatingSystem.IsWindows() && File.GetUnixFileMode(path) != Owner))
        {
            return false;
        }

        var existing = await BoundedReader.ReadFile(path, ObtainiumImport.MaxBytes, cancellationToken).ConfigureAwait(false);
        var isCurrent = existing.AsSpan().SequenceEqual(content);
        CryptographicOperations.ZeroMemory(existing);
        return isCurrent;
    }
}
