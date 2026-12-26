namespace SharedKernel.Forge;

/// <summary>How a train ended.</summary>
/// <param name="QueueEmptied">Whether nothing was left waiting.</param>
/// <param name="Parked">The pull requests that need a person, with the reason.</param>
/// <param name="Stranded">The pull requests whose head branch the forge kept after they landed, with the branch.</param>
public sealed record TrainResult(bool QueueEmptied, IReadOnlyDictionary<long, string> Parked, IReadOnlyDictionary<long, string> Stranded)
{
    /// <summary>Gets whether another train held the lock, so this invocation only reported on it.</summary>
    public bool Joined { get; init; }

    /// <summary>Gets whether the running train parked a pull request whose branch is checked out where this invocation started.</summary>
    public bool OwesWork { get; init; }

    /// <summary>
    /// Gets whether the queue was cleared with nothing parked and nothing stranded, or, for an invocation that joined a running
    /// train, whether that train waits for nothing from this worktree.
    /// </summary>
    public bool Succeeded => Joined ? !OwesWork : QueueEmptied && Parked.Count == 0 && Stranded.Count == 0;
}
