namespace SharedKernel.Forge;

/// <summary>Builds what a running train publishes about a round, for an invocation that finds it running.</summary>
internal static class TrainRoundSnapshot
{
    /// <summary>Creates the published state of a round.</summary>
    /// <param name="times">When the train gives up, and now.</param>
    /// <param name="rows">The open pull requests of the round.</param>
    /// <param name="step">What the round does.</param>
    /// <param name="candidate">The open candidate, if any.</param>
    /// <param name="parks">The parked pull requests.</param>
    /// <param name="stranded">The head branches that outlived their pull request, by number.</param>
    public static TrainRound Create(
        (DateTimeOffset Deadline, DateTimeOffset Now) times,
        IReadOnlyList<QueuedPullRequest> rows,
        QueueStep step,
        Candidate? candidate,
        TrainParks parks,
        IReadOnlyDictionary<long, string> stranded) => new(
            Environment.ProcessId,
            times.Deadline,
            times.Now,
            [.. rows.Where(static row => !row.Parked).Select(static row => new TrainRoundRow(row.Number, row.Head, row.Sha, TrainText.Of(row.Status), row.Behind))],
            [.. step.Merge.Select(static row => row.Number)],
            candidate is null ? null : new TrainRoundCandidate(candidate.Number, candidate.Branch, [.. candidate.Members.Select(static member => member.Number)]),
            step.Sync?.Number,
            [.. parks.Reasons.OrderBy(static entry => entry.Key).Select(entry => new TrainRoundPark(entry.Key, parks.Rows[entry.Key].Head, parks.Rows[entry.Key].Sha, entry.Value))],
            [.. stranded.OrderBy(static entry => entry.Key).Select(static entry => new TrainRoundPark(entry.Key, entry.Value, string.Empty, "merged, but the forge kept the head branch"))]);
}
