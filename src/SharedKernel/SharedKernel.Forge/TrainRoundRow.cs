namespace SharedKernel.Forge;

/// <summary>A waiting pull request in a published round.</summary>
/// <param name="Number">The number.</param>
/// <param name="Head">The reference with the changes.</param>
/// <param name="Sha">The commit that the head is at.</param>
/// <param name="Status">What its checks say.</param>
/// <param name="Behind">The commits of the base that it lacks.</param>
internal sealed record TrainRoundRow(long Number, string Head, string Sha, string Status, int Behind);
