namespace SharedKernel.Forge;

/// <summary>The content of <c>.config/sharedkernel-forge.json</c>.</summary>
/// <param name="Version">The format version: 1.</param>
/// <param name="Remote">The Git remote of the forge repository.</param>
/// <param name="Trunk">The branch that pull requests land on.</param>
/// <param name="CandidatePrefix">The start of the name of a candidate branch.</param>
/// <param name="BatchSize">The most pull requests in one candidate.</param>
/// <param name="BatchWaitSeconds">The seconds that an unchanged queue waits for more members.</param>
/// <param name="FirstTypes">The Conventional Commits types that go first.</param>
/// <param name="MergeStyle">How a single pull request lands: <c>merge</c>, <c>squash</c> or <c>fast-forward-only</c>.</param>
/// <param name="CandidateMergeStyle">How a candidate lands: <c>merge</c> or <c>fast-forward-only</c>.</param>
/// <param name="RequireUpToDate">Whether a pull request must contain the tip of its base before it lands.</param>
/// <param name="AcceptBranchless">Whether pull requests that were pushed without a branch are landed.</param>
internal sealed record TrainPolicyDocument(
    int Version,
    string Remote,
    string Trunk,
    string CandidatePrefix,
    int BatchSize,
    int BatchWaitSeconds,
    IReadOnlyList<string> FirstTypes,
    string MergeStyle,
    string CandidateMergeStyle,
    bool RequireUpToDate,
    bool AcceptBranchless);
