namespace SharedKernel.Forge;

/// <summary>How a forge lands a pull request.</summary>
public enum MergeStyle
{
    /// <summary>A merge commit that keeps the commits of the pull request.</summary>
    Merge,

    /// <summary>One new commit with all changes.</summary>
    Squash,

    /// <summary>The base branch moves to the head of the pull request, and nothing lands unless that is possible.</summary>
    FastForwardOnly,
}
