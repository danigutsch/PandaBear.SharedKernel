using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Lands one pull request outside a train.</summary>
internal static class SingleLanding
{
    /// <summary>
    /// Lands pull request <paramref name="number"/> when it is mergeable, not stacked and not left alone, and its checks
    /// succeeded or are ignored. Without force it only says whether it would be sent to the forge.
    /// </summary>
    /// <exception cref="ForgeException">The forge refuses a read or does not answer.</exception>
    public static async Task<bool> Land(TrainParts train, long number, (bool IgnoreChecks, bool Force) mode, Action<string> say, CancellationToken cancellationToken)
    {
        var rows = await new QueueSurvey(train.Forge, train.Policy).Read(new Dictionary<long, string>(), cancellationToken).ConfigureAwait(false);
        var row = rows.FirstOrDefault(candidate => candidate.Number == number);
        var refusal = row switch
        {
            null => "it is not an open pull request",
            { Refused: { } reason } => reason,
            { Mergeable: false } => QueuePlanner.ParkConflict,
            _ when StackRelation.Stacked(rows.Where(static entry => entry.Refused is null || entry.Parked).Select(static entry => (entry.Head, entry.Base))).ContainsKey(row.Head) => $"it is stacked on {row.Base}, which has not landed; merging it would move its commits into that branch and not into {train.Policy.Trunk}",
            { Status: not CheckState.Success } when !mode.IgnoreChecks => $"its checks are {TrainText.Of(row.Status)}",
            _ => null,
        };
        if (row is null || refusal is not null)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"#{number} not merged: {refusal}"));
            return false;
        }

        if (!mode.Force)
        {
            say(string.Create(CultureInfo.InvariantCulture, $"would merge #{number} {row.Head} ({TrainText.Of(row.Status)}). Preview only; pass --mode.Force to merge."));
            return true;
        }

        string? refused = null;
        try
        {
            await train.Forge.Merge(number, new MergeRequest(row.Sha, train.Policy.MergeStyle, DeleteBranch: true), cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException exception)
        {
            // WHY: never sent again. A call without an answer may have landed, so the pull request is read back.
            refused = exception.Message;
        }

        var after = await train.Forge.Read(number, cancellationToken).ConfigureAwait(false);
        say(after.IsMerged
            ? string.Create(CultureInfo.InvariantCulture, $"#{number} {row.Head} MERGED")
            : string.Create(CultureInfo.InvariantCulture, $"#{number} not merged: {refused ?? "the forge accepted the call and has not merged it"}"));
        return after.IsMerged;
    }
}
