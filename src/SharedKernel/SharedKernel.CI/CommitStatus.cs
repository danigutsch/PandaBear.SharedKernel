namespace SharedKernel.CI;

/// <summary>The latest status that a check reported on a commit.</summary>
/// <param name="Context">The context that names the check, such as <c>check / test (pull_request)</c>.</param>
/// <param name="State">The state as the forge spells it, such as <c>success</c>, <c>pending</c>, or <c>failure</c>.</param>
public sealed record CommitStatus(string Context, string State);
