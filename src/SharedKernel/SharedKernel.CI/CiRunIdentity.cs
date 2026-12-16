namespace SharedKernel.CI;

/// <summary>The workflow, run, attempt, event and commit that a CI run manifest identifies.</summary>
public sealed class CiRunIdentity
{
    /// <summary>Creates the identity of a run.</summary>
    /// <param name="workflow">The workflow name.</param>
    /// <param name="runId">The run identifier.</param>
    /// <param name="runAttempt">The attempt of the run, starting at 1.</param>
    /// <param name="eventName">The event that started the run.</param>
    /// <param name="checkedCommit">The commit the run checked out.</param>
    /// <param name="pullRequestHead">The head commit of the pull request, or <see langword="null"/> or empty for another event.</param>
    /// <exception cref="ArgumentException">A text argument other than the pull request head is <see langword="null"/> or blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The attempt is below 1.</exception>
    public CiRunIdentity(string workflow, string runId, int runAttempt, string eventName, string checkedCommit, string? pullRequestHead)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentException.ThrowIfNullOrWhiteSpace(checkedCommit);
        ArgumentOutOfRangeException.ThrowIfLessThan(runAttempt, 1);
        Workflow = workflow;
        RunId = runId;
        RunAttempt = runAttempt;
        EventName = eventName;
        CheckedCommit = checkedCommit;
        PullRequestHead = pullRequestHead;
    }

    /// <summary>Gets the workflow name.</summary>
    public string Workflow { get; }

    /// <summary>Gets the run identifier.</summary>
    public string RunId { get; }

    /// <summary>Gets the attempt of the run, starting at 1.</summary>
    public int RunAttempt { get; }

    /// <summary>Gets the event that started the run.</summary>
    public string EventName { get; }

    /// <summary>Gets the commit the run checked out.</summary>
    public string CheckedCommit { get; }

    /// <summary>Gets the head commit of the pull request, or <see langword="null"/> or empty for another event.</summary>
    public string? PullRequestHead { get; }
}
