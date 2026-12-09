using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Prints each verdict as it is reached, passes to standard output and failures to standard error, and remembers whether any failed.</summary>
internal sealed class SmokeReport(InvocationConfiguration io, CancellationToken ct)
{
    /// <summary>Gets a value indicating whether any verdict failed.</summary>
    internal bool Failed { get; private set; }

    /// <summary>Gets the exit code: 1 when any verdict failed, otherwise 0.</summary>
    internal int ExitCode => Failed ? 1 : 0;

    /// <summary>Prints one verdict.</summary>
    internal async Task Add(SmokeVerdict verdict)
    {
        if (verdict.Passed)
        {
            await io.Output.WriteLineAsync($"OK {verdict.Message}".AsMemory(), ct).ConfigureAwait(false);
            return;
        }

        Failed = true;
        await io.Error.WriteLineAsync($"FAIL {verdict.Message}".AsMemory(), ct).ConfigureAwait(false);
    }
}
