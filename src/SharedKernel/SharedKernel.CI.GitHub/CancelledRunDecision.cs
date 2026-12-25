using System.Globalization;

namespace SharedKernel.CI.GitHub;

/// <summary>Decides from what GitHub reports whether a cancelled run may be rerun. Each method returns the reason not to, or <see langword="null"/>.</summary>
internal static class CancelledRunDecision
{
    /// <summary>A run that reached this attempt is not rerun, so a run that keeps being cancelled cannot loop.</summary>
    public const int MaxAttempts = 3;

    /// <summary>Checks the run itself: a cancelled pull request run of a branch of <paramref name="repository"/>, below the attempt cap.</summary>
    public static string? RefuseRun(WorkflowRun run, string repository)
    {
        if (run.Event != "pull_request")
        {
            return "it is not a pull_request run";
        }

        if (run.Status != "completed" || run.Conclusion != "cancelled")
        {
            return "it is not cancelled";
        }

        if (!string.Equals(run.HeadRepository?.FullName, repository, StringComparison.OrdinalIgnoreCase))
        {
            return "its head branch is not in this repository";
        }

        return run.RunAttempt >= MaxAttempts
            ? string.Create(CultureInfo.InvariantCulture, $"it was cancelled in attempt {run.RunAttempt}, and only a run below attempt {MaxAttempts} is rerun")
            : null;
    }

    /// <summary>
    /// Checks the run against <paramref name="runs"/>, the pull request runs of its workflow on its head commit. The newest run decides a
    /// required check, so only that one is worth a rerun. A duplicate run in the same concurrency group can only have
    /// cancelled it while alive, so without an older run that outlived its start, a person or a newer commit cancelled it.
    /// </summary>
    public static string? RefuseAmong(WorkflowRun run, IReadOnlyList<WorkflowRun> runs)
    {
        // WHY: A run whose jobs were all skipped, such as one for an unrelated label, reports no result and has a concurrency group of its own.
        var others = runs.Where(other => other.Id != run.Id && other.Conclusion != "skipped").ToArray();
        var newest = others.Select(static other => other.Id).DefaultIfEmpty().Max();
        if (newest > run.Id)
        {
            return string.Create(CultureInfo.InvariantCulture, $"run {newest} is newer on the same commit and decides the check");
        }

        return others.Any(other => other.Status != "completed" || other.UpdatedAt >= run.RunStartedAt)
            ? null
            : "no other run of its workflow on the same commit was alive when it started, so a person or a newer commit cancelled it";
    }

    /// <summary>Checks that the head commit of the run is still the head of one of <paramref name="pullRequests"/>, the open ones of its branch.</summary>
    public static string? RefuseSuperseded(WorkflowRun run, IReadOnlyList<OpenPullRequest> pullRequests) =>
        pullRequests.Any(pullRequest => pullRequest.Head.Sha == run.HeadSha)
            ? null
            : "its commit is not the head of an open pull request";
}
