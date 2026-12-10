using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one pool plan document, prints the decided action and changes nothing.</summary>
internal static class PoolPlanOperator
{
    /// <summary>Reads <paramref name="input"/>, or standard input for <c>-</c>, and prints the plan as JSON. A refusal prints a diagnostic and exits 1.</summary>
    internal static async Task<int> Run(InvocationConfiguration io, string input, CancellationToken ct, Func<Stream>? openStandardInput = null)
    {
        string plan;
        try
        {
            var bytes = await PolicyInputFile.Read(input, true, ct, openStandardInput).ConfigureAwait(false);
            plan = PoolPlanner.Plan(PoolPlanReader.Read(PolicyNodes.FromJson(bytes))).ToJsonString();
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "pool plan input", exception, ct).ConfigureAwait(false);
        }

        await io.Output.WriteLineAsync(plan.AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
