using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Lands a stack as one candidate pull request and waits for its one round of checks.</summary>
/// <param name="forge">The forge.</param>
/// <param name="policy">The rules of the repository.</param>
/// <param name="time">The clock.</param>
/// <param name="delay">Pauses between two readings.</param>
/// <param name="say">Reports what happens.</param>
internal sealed class StackLanding(IPullRequestForge forge, TrainPolicy policy, TimeProvider time, Func<TimeSpan, CancellationToken, Task> delay, Action<string> say)
{
    /// <summary>Opens the candidate, waits for its checks, and lands it. A candidate that does not land is removed.</summary>
    /// <returns>Whether the stack landed and no branch was left behind.</returns>
    public async Task<bool> Land(IReadOnlyList<QueuedPullRequest> layers, TrainOptions options, Candidates candidates, CancellationToken cancellationToken)
    {
        var deadline = time.GetUtcNow() + options.Duration;
        Candidate? candidate = null;
        try
        {
            while (time.GetUtcNow() < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                candidate ??= await candidates.Start(layers, allOrNothing: true, cancellationToken).ConfigureAwait(false);
                if (candidate is null)
                {
                    return false;
                }

                var rows = await new QueueSurvey(forge, policy).Read(new Dictionary<long, string>(), cancellationToken).ConfigureAwait(false);
                var mine = rows.FirstOrDefault(row => row.Number == candidate.Number);
                if (mine is null or { Status: CheckState.Failure })
                {
                    say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number} {(mine is null ? "is no longer open" : "is RED")}; the stack did not land"));
                    return false;
                }

                if (mine is { Status: CheckState.Success, Mergeable: true, Behind: 0 })
                {
                    var landing = candidate;
                    candidate = null;
                    return await candidates.Land(landing, cancellationToken).ConfigureAwait(false) && candidates.Stranded.Count == 0;
                }

                if (!mine.Mergeable || mine.Behind > 0)
                {
                    say(string.Create(CultureInfo.InvariantCulture, $"candidate #{candidate.Number}: {policy.Trunk} moved under it, rebuilding"));
                    await candidates.Drop(candidate.Number, candidate.Branch, cancellationToken).ConfigureAwait(false);
                    candidate = null;
                    continue;
                }

                say(string.Create(CultureInfo.InvariantCulture, $"waiting on candidate #{candidate.Number} ({mine.Status.ToString().ToLowerInvariant()})"));
                await delay(options.Interval, cancellationToken).ConfigureAwait(false);
            }

            say("the time is up and the checks of the candidate have not finished; the stack did not land");
            return false;
        }
        finally
        {
            if (candidate is not null)
            {
                // WHY: a candidate left open would be judged as a pull request of its own. The caller may have cancelled, so this cleanup has its own token.
                await candidates.Drop(candidate.Number, candidate.Branch, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
