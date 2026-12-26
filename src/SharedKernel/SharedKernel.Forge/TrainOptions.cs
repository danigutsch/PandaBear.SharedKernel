namespace SharedKernel.Forge;

/// <summary>How long and how often a train works.</summary>
/// <param name="Duration">How long the train runs before it gives up.</param>
/// <param name="Interval">The pause between two rounds that have nothing to do.</param>
/// <param name="Watch">Whether the train keeps running to the end of <paramref name="Duration"/> after the queue is clear, to take the next pull request.</param>
public sealed record TrainOptions(TimeSpan Duration, TimeSpan Interval, bool Watch);
