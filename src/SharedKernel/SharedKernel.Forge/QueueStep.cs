namespace SharedKernel.Forge;

/// <summary>What a round does with the queue. At most one of merging, batching and re-syncing happens.</summary>
/// <param name="Merge">The pull request to land now; empty or one.</param>
/// <param name="Park">The pull requests that need a person, each with the reason.</param>
/// <param name="Sync">The branch to re-sync, or <see langword="null"/>.</param>
/// <param name="Batch">The members of a candidate to build; empty or at least two.</param>
internal sealed record QueueStep(
    IReadOnlyList<QueuedPullRequest> Merge,
    IReadOnlyList<(QueuedPullRequest Row, string Why)> Park,
    QueuedPullRequest? Sync,
    IReadOnlyList<QueuedPullRequest> Batch)
{
    /// <summary>Gets the step that does nothing.</summary>
    public static QueueStep Idle { get; } = new([], [], null, []);
}
