namespace SharedKernel.Forge;

/// <summary>A parked or stranded pull request in a published round.</summary>
/// <param name="Number">The number.</param>
/// <param name="Head">The reference with the changes.</param>
/// <param name="Sha">The commit that the verdict is about; empty for a stranded branch.</param>
/// <param name="Why">The reason.</param>
internal sealed record TrainRoundPark(long Number, string Head, string Sha, string Why);
