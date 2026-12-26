namespace SharedKernel.Forge;

/// <summary>The candidate of a published round.</summary>
/// <param name="Number">The number of the candidate pull request.</param>
/// <param name="Branch">The candidate branch.</param>
/// <param name="Members">The numbers of its members.</param>
internal sealed record TrainRoundCandidate(long Number, string Branch, IReadOnlyList<long> Members);
