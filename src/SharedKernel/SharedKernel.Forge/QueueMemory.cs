namespace SharedKernel.Forge;

/// <summary>What a train remembers from its earlier rounds, which one round cannot work out.</summary>
/// <param name="Resynced">The pull requests that this run already re-synced because their failure was contradicted.</param>
/// <param name="Suspects">The half of a red candidate that is under suspicion, or <see langword="null"/> when nothing is being bisected.</param>
/// <param name="Culprits">The pull requests that a bisection isolated, which never join a batch again in this run.</param>
/// <param name="Waited">Whether the queue has stood still for the batch wait of the policy.</param>
internal sealed record QueueMemory(IReadOnlySet<long> Resynced, IReadOnlySet<long>? Suspects, IReadOnlySet<long> Culprits, bool Waited)
{
    /// <summary>Gets the memory of a train that has just started.</summary>
    public static QueueMemory Empty { get; } = new(new HashSet<long>(), null, new HashSet<long>(), Waited: false);
}
