namespace SharedKernel.CI;

/// <summary>Whether a job can be skipped because its tree already passed.</summary>
/// <param name="Skip"><see langword="true"/> only when a parent with the same tree is proven green; every doubt is <see langword="false"/>.</param>
/// <param name="Reason">Why, in one line without control characters.</param>
public sealed record GreenTreeDecision(bool Skip, string Reason);
