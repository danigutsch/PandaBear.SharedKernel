namespace SharedKernel.Forge;

/// <summary>How a train ended, which outlives the train.</summary>
/// <param name="ProcessId">The process of the train.</param>
/// <param name="Ended">When it ended.</param>
/// <param name="QueueEmptied">Whether it left nothing waiting.</param>
/// <param name="Queue">The numbers that were still waiting.</param>
internal sealed record TrainEnd(int ProcessId, DateTimeOffset Ended, bool QueueEmptied, IReadOnlyList<long> Queue);
