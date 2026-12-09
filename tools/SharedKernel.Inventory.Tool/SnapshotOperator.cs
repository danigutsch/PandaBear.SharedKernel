using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the desired and the live periodic snapshot tasks and decides which of them need changing. It reads one input and nothing else.</summary>
internal static class SnapshotOperator
{
    /// <summary>Reads <paramref name="input"/>, or standard input for <c>-</c>. <c>plan</c> prints the plan as JSON and exits 0; <c>verify</c> prints a line for each task and exits 1 when any task needs a change.</summary>
    internal static async Task<int> Run(InvocationConfiguration io, string input, bool verify, CancellationToken ct, Func<Stream>? openStandardInput = null)
    {
        JsonObject plan;
        try
        {
            plan = SnapshotPlanner.Plan(PolicyNodes.FromJson(await PolicyInputFile.Read(input, true, ct, openStandardInput).ConfigureAwait(false)));
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "snapshot input", exception, ct).ConfigureAwait(false);
        }

        if (!verify)
        {
            await io.Output.WriteLineAsync(plan.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        var report = new SmokeReport(io, ct);
        foreach (var action in plan["actions"]!.AsArray())
        {
            var label = $"snapshot {PolicyNodes.ComparableText(action!["dataset"])} {PolicyNodes.ComparableText(action["name_format"])}";
            var kind = action["action"]!.GetValue<string>();
            var reason = action["reason"]!.GetValue<string>();
            await report.Add(kind == "noop" ? SmokeVerdict.Pass($"{label}: {reason}") : SmokeVerdict.Fail($"{label}: {kind} needed ({reason})")).ConfigureAwait(false);
        }

        return report.ExitCode;
    }
}
