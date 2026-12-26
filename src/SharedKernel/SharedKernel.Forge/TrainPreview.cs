using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Describes what the first round of a train would do.</summary>
internal static class TrainPreview
{
    /// <summary>Reads the queue and returns one line per pull request, then one line per action, without changing anything.</summary>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    public static async Task<IReadOnlyList<string>> Describe(IPullRequestForge forge, TrainPolicy policy, CancellationToken cancellationToken)
    {
        var rows = await new QueueSurvey(forge, policy).Read(new Dictionary<long, string>(), cancellationToken).ConfigureAwait(false);
        var step = QueuePlanner.Plan(rows, policy, QueueMemory.Empty with { Waited = true });
        List<string> lines = [.. rows.Select(static row => row.Refused is null
            ? string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head} -> {row.Base}: {TrainText.Of(row.Status)}, {row.Behind} behind, {(row.Mergeable ? "mergeable" : "not mergeable")}")
            : string.Create(CultureInfo.InvariantCulture, $"#{row.Number} is left alone: {row.Refused}"))];
        lines.AddRange(step.Merge.Select(static row => string.Create(CultureInfo.InvariantCulture, $"would merge #{row.Number}")));
        lines.AddRange(step.Park.Select(static entry => string.Create(CultureInfo.InvariantCulture, $"would park #{entry.Row.Number}: {entry.Why}")));
        if (step.Batch.Count > 0)
        {
            lines.Add("would build a candidate of " + string.Join(' ', step.Batch.Select(static row => string.Create(CultureInfo.InvariantCulture, $"#{row.Number}"))));
        }

        if (step.Sync is { } sync)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"would re-sync #{sync.Number} {sync.Head} onto {sync.Base}"));
        }

        if (rows.Count == 0)
        {
            lines.Add("queue clear");
        }

        return lines;
    }
}
