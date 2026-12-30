namespace SharedKernel.Forge;

/// <summary>The rules of one repository for its merge train and its stacks. The consuming repository supplies every value.</summary>
/// <param name="Remote">The Git remote of the forge repository, such as <c>origin</c>.</param>
/// <param name="Trunk">The branch that pull requests land on.</param>
/// <param name="CandidatePrefix">The start of the name of a candidate branch, such as <c>train/candidate-</c>.</param>
/// <param name="BatchSize">The most pull requests in one candidate, and the number that starts one without waiting. With 1 nothing is batched, and a behind branch is re-synced on its own.</param>
/// <param name="BatchWait">How long an unchanged queue of at least two candidates for a batch waits for more before it starts one.</param>
/// <param name="FirstTypes">The Conventional Commits types, such as <c>fix</c>, whose pull requests go first among those that are equally ready.</param>
/// <param name="MergeStyle">How a single pull request lands.</param>
/// <param name="CandidateMergeStyle">
/// How a candidate lands. <see cref="MergeStyle.FastForwardOnly"/> makes the trunk exactly the commit that the checks judged, and
/// the forge refuses it when the trunk has moved.
/// </param>
/// <param name="RequireUpToDate">
/// Whether a pull request must contain the tip of its base before it lands. With it, a behind branch is re-synced or batched;
/// without it, a behind branch lands as it is and nothing is rebased.
/// </param>
/// <param name="AcceptBranchless">
/// Whether pull requests that were pushed without a branch (<c>refs/pull/N/head</c>) are landed. Such a push needs no write
/// access to the repository, so accept them only where everyone who can open a pull request may also land one.
/// </param>
public sealed record TrainPolicy(
    string Remote,
    string Trunk,
    string CandidatePrefix,
    int BatchSize,
    TimeSpan BatchWait,
    IReadOnlyList<string> FirstTypes,
    MergeStyle MergeStyle,
    MergeStyle CandidateMergeStyle,
    bool RequireUpToDate,
    bool AcceptBranchless);
