namespace SharedKernel.CI.GitHub;

/// <summary>Reruns the workflow runs that decide the required checks of a pull request.</summary>
public static class GitHubPullRequestRuns
{
    /// <summary>
    /// Reruns, as a whole, the newest <c>pull_request</c> run of each of <paramref name="workflows"/> on the commit
    /// <paramref name="headSha"/>, so the required checks of a pull request with that head are decided again. A run that has
    /// not completed is left to finish, and a workflow without such a run is reported. The newest run is taken from the 100 newest
    /// <c>pull_request</c> runs of the commit, which one request lists.
    /// </summary>
    /// <param name="runs">The workflow runs of the repository.</param>
    /// <param name="headSha">The head commit of the pull request.</param>
    /// <param name="workflows">The names of the workflows, as their <c>name</c> keys spell them. A name that is repeated counts once.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>What was done for each workflow, in the order of <paramref name="workflows"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="HttpRequestException">GitHub refused a request, or the connection failed. Runs of earlier workflows stay rerun.</exception>
    /// <exception cref="InvalidDataException">GitHub returned an answer that is not valid or too large.</exception>
    /// <exception cref="TimeoutException">A request took too long.</exception>
    public static async Task<IReadOnlyList<PullRequestRunOutcome>> RerunPullRequestRuns(
        this GitHubWorkflowRuns runs, string headSha, IReadOnlyList<string> workflows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(headSha);
        ArgumentNullException.ThrowIfNull(workflows);
        var found = await runs.ListPullRequestRuns(headSha, ct).ConfigureAwait(false);
        IReadOnlyList<PullRequestRunOutcome> outcomes =
            [.. workflows.Distinct(StringComparer.Ordinal).Select(workflow => Decide(workflow, found.Where(run => run.Name == workflow).MaxBy(static run => run.Id)))];
        foreach (var outcome in outcomes.Where(static outcome => outcome.Rerun))
        {
            await runs.Rerun(outcome.RunId.GetValueOrDefault(), ct).ConfigureAwait(false);
        }

        return outcomes;
    }

    private static PullRequestRunOutcome Decide(string workflow, WorkflowRun? newest) =>
        new(workflow, newest?.Id, newest is { Status: "completed" });
}
