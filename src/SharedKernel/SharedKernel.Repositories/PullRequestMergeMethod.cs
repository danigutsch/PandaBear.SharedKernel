namespace SharedKernel.Repositories;

/// <summary>How the commits of a pull request get into the target branch.</summary>
public enum PullRequestMergeMethod
{
    /// <summary>One commit with all changes.</summary>
    Squash,

    /// <summary>A merge commit that keeps the commits of the branch.</summary>
    Merge,
}
