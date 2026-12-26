namespace SharedKernel.Forge;

/// <summary>The latest status of one check of a commit.</summary>
/// <param name="Context">The name of the check, such as <c>check / test (pull_request)</c>.</param>
/// <param name="State">The state that the forge reports, such as <c>success</c>, <c>pending</c> or <c>failure</c>.</param>
/// <param name="TargetAddress">The address of the run that reported it, or <see langword="null"/>.</param>
public sealed record CommitCheck(string Context, string State, string? TargetAddress);
