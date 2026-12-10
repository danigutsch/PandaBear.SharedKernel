using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Prints why each candidate is not proven and records the proven ones, which is the only thing a window check writes.</summary>
internal static class ImmichWindowReport
{
    /// <summary>Prints every gap, then merges the proven identifiers into the output file unless none is proven, and returns the exit code.</summary>
    /// <exception cref="InvalidDataException">The existing output file is oversized.</exception>
    /// <exception cref="IOException">The output file cannot be read or replaced.</exception>
    internal static async Task<int> Write(InvocationConfiguration io, string output, IReadOnlyList<string> candidates, ImmichWindowOutcome outcome, CancellationToken ct)
    {
        foreach (var id in candidates)
        {
            foreach (var gap in outcome.Gaps[id])
            {
                await io.Error.WriteLineAsync($"{ForgejoOutputText.Clean(id)}: {gap}".AsMemory(), ct).ConfigureAwait(false);
            }
        }

        if (outcome.Proven.Count == 0)
        {
            await io.Error.WriteLineAsync($"0 of {candidates.Count} candidate(s) verified; the output file was left as it was.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var listed = await ImmichWindowOutput.Merge(output, outcome.Proven, ct).ConfigureAwait(false);
        await io.Output.WriteLineAsync($"{outcome.Proven.Count} of {candidates.Count} candidate(s) verified; the output file now lists {listed}".AsMemory(), ct).ConfigureAwait(false);
        return outcome.Proven.Count == candidates.Count ? 0 : 1;
    }
}
