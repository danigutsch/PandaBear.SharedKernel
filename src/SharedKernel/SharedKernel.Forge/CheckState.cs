namespace SharedKernel.Forge;

/// <summary>What the checks of a commit say, once a failure that is no verdict about the commit is told apart from one that is.</summary>
public enum CheckState
{
    /// <summary>No check has reported.</summary>
    None,

    /// <summary>A check is still running, or a required one has not reported.</summary>
    Pending,

    /// <summary>Every check that counts succeeded.</summary>
    Success,

    /// <summary>A check failed on the commit itself.</summary>
    Failure,

    /// <summary>The failure belongs to a run that was cancelled or is still going, so another result is coming.</summary>
    Cancelled,

    /// <summary>The failure names a run that finished with every job green, so nothing will replace it except a new head.</summary>
    Contradicted,
}
