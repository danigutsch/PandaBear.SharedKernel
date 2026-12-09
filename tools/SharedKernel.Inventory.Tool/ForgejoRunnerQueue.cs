using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asks the instance which Actions jobs are waiting or running, so that stopping a runner can be refused. The instance-wide admin list is used on purpose:
/// work arrives through every owner's registration, and an owner-scoped question would answer for part of the fleet and read as idle. A list that cannot be
/// read is never read as empty: the session turns any failure into exit 1.
/// </summary>
internal static class ForgejoRunnerQueue
{
    /// <summary>Prints the unfinished jobs. Without <paramref name="refuseIfBusy"/> a queue is news and the exit code is 0; with it, any job makes the exit code 1.</summary>
    internal static async Task<int> Run(TextWriter output, ForgejoRunnerApi api, bool refuseIfBusy, CancellationToken ct)
    {
        var jobs = await api.Jobs(ct).ConfigureAwait(false);
        if (jobs.Count == 0)
        {
            await output.WriteLineAsync("OK the forge has no job running and none queued: stopping the runner now costs only the time it is down.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        foreach (var job in jobs)
        {
            await output.WriteLineAsync($"  {Describe(job)}".AsMemory(), ct).ConfigureAwait(false);
        }

        var count = jobs.Count.ToString(CultureInfo.InvariantCulture);
        if (!refuseIfBusy)
        {
            await output.WriteLineAsync($"NOTE {count} unfinished job(s) above. Nothing is refused here; the apply step is what declines.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        await output.WriteLineAsync($"REFUSING: {count} job(s) are running or waiting at the forge. A shared runner runs few jobs at a time, so stopping it now cancels or delays somebody else's work, and a cancelled run reports as a failure on the commit without paging anyone. Run again when the queue is empty.".AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }

    private static string Describe(JsonObject job)
        => ForgejoOutputText.Clean($"{Field(job, "status")} {Field(job, "name")} (run {Field(job, "run_id")}, repo_id {Field(job, "repo_id")})");

    private static string Field(JsonObject job, string name) => job[name]?.ToString() is { Length: > 0 } text ? text : "?";
}
