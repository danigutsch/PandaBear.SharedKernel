using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Prints each verdict as it is reached, passes to standard output and everything else to standard error, and remembers the highest exit code.</summary>
internal sealed class SmokeReport(InvocationConfiguration io, CancellationToken ct)
{
    /// <summary>Gets a value indicating whether any verdict was not a pass.</summary>
    internal bool Failed => ExitCode != ToolExitCodes.Success;

    /// <summary>Gets the highest exit code of the verdicts.</summary>
    internal int ExitCode { get; private set; }

    /// <summary>Prints one verdict.</summary>
    internal async Task Add(SmokeVerdict verdict)
    {
        ExitCode = Math.Max(ExitCode, verdict.ExitCode);
        var (writer, label) = verdict.ExitCode switch
        {
            ToolExitCodes.Success => (io.Output, "OK"),
            ToolExitCodes.Failed => (io.Error, "FAIL"),
            _ => (io.Error, "UNPROVEN")
        };
        await writer.WriteLineAsync($"{label} {verdict.Message}".AsMemory(), ct).ConfigureAwait(false);
    }
}
