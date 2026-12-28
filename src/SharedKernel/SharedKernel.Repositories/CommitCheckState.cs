namespace SharedKernel.Repositories;

/// <summary>What the checks of a forge say about one commit.</summary>
public enum CommitCheckState
{
    /// <summary>The forge has no check for the commit, or none that passed or failed. This is never the same as passed.</summary>
    None,

    /// <summary>At least one check has not finished, and none failed.</summary>
    Pending,

    /// <summary>At least one check failed, was canceled or needs a person.</summary>
    Failed,

    /// <summary>At least one check passed, and none failed or is still running.</summary>
    Passed,
}
