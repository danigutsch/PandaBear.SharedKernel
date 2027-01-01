using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Tool;

/// <summary>Runs the commands and reports their findings.</summary>
internal static class CommandExecution
{
    /// <summary>Runs a command and prints the message of a refusal or a host failure instead of failing.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="action">The command, which gets the writer of its output.</param>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action)
    {
        try
        {
            return await action(parseResult.InvocationConfiguration.Output).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, "The command was canceled.").ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, exception.Message).ConfigureAwait(false);
        }

        return ToolExitCodes.NoResult;
    }

    /// <summary>Writes a line for each finding and each of its details, and returns the exit code of the worst one.</summary>
    public static async Task<int> Report(TextWriter output, IReadOnlyList<BackupFinding> findings)
    {
        foreach (var finding in findings)
        {
            await WriteLines(output, $"{Label(finding.Verdict),-7}  {finding.Name}  {finding.Message}").ConfigureAwait(false);
            foreach (var detail in finding.Details ?? [])
            {
                // WHY: A detail can hold text from the server. Its line breaks are escaped too, so it cannot look like another finding.
                await WriteLines(output, $"{"detail",-7}  {finding.Name}  {ControlCharacters.Escape(detail)}").ConfigureAwait(false);
            }
        }

        return ExitCode(findings);
    }

    /// <summary>Writes a message with its control characters escaped, also after a cancellation.</summary>
    public static async Task WriteLines(TextWriter writer, string message)
    {
        foreach (var line in ControlCharacters.EscapeLines(message))
        {
            // WHY: The reason of a canceled run must still appear, and its canceled token would drop it.
            await writer.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static string Label(BackupVerdict verdict) => verdict switch
    {
        BackupVerdict.Passed => "passed",
        BackupVerdict.Dormant => "dormant",
        BackupVerdict.Pending => "pending",
        BackupVerdict.Failed => "failed",
        _ => "refused",
    };

    /// <summary>Returns the exit code of the worst finding.</summary>
    private static int ExitCode(IReadOnlyList<BackupFinding> findings) => findings.Max(static finding => finding.Verdict) switch
    {
        BackupVerdict.Passed or BackupVerdict.Dormant => ToolExitCodes.Success,
        BackupVerdict.Pending or BackupVerdict.Failed => ToolExitCodes.Failed,
        _ => ToolExitCodes.NoResult,
    };
}
