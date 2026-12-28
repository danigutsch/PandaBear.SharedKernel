namespace SharedKernel.Repositories;

/// <summary>How a merge ended.</summary>
public enum PullRequestMergeOutcome
{
    /// <summary>The pull request was merged at the expected commit.</summary>
    Merged,

    /// <summary>The branch has another commit than the expected one, so nothing was merged.</summary>
    HeadMoved,

    /// <summary>The forge did not merge: the pull request is a draft, has conflicts, is protected, or the token may not merge.</summary>
    Refused,
}
