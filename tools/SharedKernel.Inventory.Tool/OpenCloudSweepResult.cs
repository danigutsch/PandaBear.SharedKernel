namespace SharedKernel.Inventory.Tool;

/// <summary>What a token sweep removed and why it stopped short, if it did.</summary>
/// <param name="Failure">The reason the sweep is incomplete or unproven, or <see langword="null"/> when every token is gone and the sweep's own token is refused.</param>
/// <param name="Removed">The identifiers of the tokens that were deleted before the sweep's own.</param>
internal sealed record OpenCloudSweepResult(string? Failure, IReadOnlyList<string> Removed);
