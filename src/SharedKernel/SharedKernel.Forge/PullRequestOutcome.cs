namespace SharedKernel.Forge;

/// <summary>What became of a pull request.</summary>
/// <param name="IsOpen">Whether it is still open.</param>
/// <param name="IsMerged">Whether the forge counts it as merged.</param>
/// <param name="HeadSha">The commit that its head is at.</param>
public sealed record PullRequestOutcome(bool IsOpen, bool IsMerged, string HeadSha);
