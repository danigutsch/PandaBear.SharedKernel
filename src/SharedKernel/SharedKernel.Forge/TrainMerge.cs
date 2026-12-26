using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Lands one pull request for a train and reads back whether it landed.</summary>
/// <param name="train">What the train works with.</param>
/// <param name="parks">Receives a pull request whose merge the forge refused.</param>
/// <param name="candidates">Tells whether the head branch outlived the pull request.</param>
/// <param name="say">Reports what happens.</param>
internal sealed class TrainMerge(TrainParts train, TrainParks parks, Candidates candidates, Action<string> say)
{
    /// <summary>
    /// Sends the merge once, at the head that was judged, and reads the pull request back. Returns the error of the reading
    /// when the forge did not say whether it landed; otherwise <see langword="null"/>.
    /// </summary>
    public async Task<ForgeException?> Merge(QueuedPullRequest row, CancellationToken cancellationToken)
    {
        string? refused = null;
        try
        {
            // WHY: the merge deletes the head branch, which is what moves a pull request stacked on it to the trunk.
            await train.Forge.Merge(row.Number, new MergeRequest(row.Sha, train.Policy.MergeStyle, DeleteBranch: true), cancellationToken).ConfigureAwait(false);
        }
        catch (ForgeException exception)
        {
            // WHY: never sent again. A call without an answer may have landed, so the pull request is read back.
            say(string.Create(CultureInfo.InvariantCulture, $"#{row.Number} merge call: {exception.Message}"));
            refused = exception.IsTransient ? null : exception.Message;
        }

        try
        {
            var after = await train.Forge.Read(row.Number, cancellationToken).ConfigureAwait(false);
            if (!after.IsMerged)
            {
                if (refused is not null)
                {
                    parks.Park(row, "the forge refused the merge: " + refused);
                }

                return null;
            }
        }
        catch (ForgeException exception)
        {
            return exception;
        }

        say(string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head} MERGED"));
        if (await candidates.BranchSurvived(row.Head, cancellationToken).ConfigureAwait(false) == true)
        {
            candidates.Strand(row);
        }

        return null;
    }
}
