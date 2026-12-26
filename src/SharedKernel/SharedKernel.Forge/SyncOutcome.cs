namespace SharedKernel.Forge;

/// <summary>How the re-sync of a branch ended. Without a park reason and without a failure, the branch was rebased and pushed.</summary>
/// <param name="Park">A verdict about the branch that needs its author, or <see langword="null"/>.</param>
/// <param name="Failure">A failure that may pass next round, or <see langword="null"/>.</param>
/// <param name="Pushed">The commit that was pushed, when the branch was re-synced.</param>
internal sealed record SyncOutcome(string? Park, string? Failure, string? Pushed = null)
{
    /// <summary>Gets the outcome of a branch that was rebased and pushed.</summary>
    public static SyncOutcome Done { get; } = new(null, null);
}
