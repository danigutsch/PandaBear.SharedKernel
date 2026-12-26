namespace SharedKernel.Forge;

/// <summary>What a running train publishes after each round, for a second invocation to read.</summary>
/// <param name="ProcessId">The process of the train.</param>
/// <param name="Deadline">When the train gives up.</param>
/// <param name="Updated">When the round was published.</param>
/// <param name="Queue">The pull requests that wait, without the parked ones.</param>
/// <param name="Merging">The numbers that the round lands.</param>
/// <param name="Candidate">The candidate in flight, or <see langword="null"/>.</param>
/// <param name="Syncing">The number that the round re-syncs, or <see langword="null"/>.</param>
/// <param name="Parked">The pull requests that need a person.</param>
/// <param name="Stranded">The pull requests whose head branch outlived them.</param>
internal sealed record TrainRound(
    int ProcessId,
    DateTimeOffset Deadline,
    DateTimeOffset Updated,
    IReadOnlyList<TrainRoundRow> Queue,
    IReadOnlyList<long> Merging,
    TrainRoundCandidate? Candidate,
    long? Syncing,
    IReadOnlyList<TrainRoundPark> Parked,
    IReadOnlyList<TrainRoundPark> Stranded);
