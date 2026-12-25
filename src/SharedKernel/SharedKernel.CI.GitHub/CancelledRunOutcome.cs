namespace SharedKernel.CI.GitHub;

/// <summary>Says whether a cancelled workflow run was rerun, and why.</summary>
/// <param name="Rerun">Whether GitHub accepted a rerun of the whole run.</param>
/// <param name="Reason">Why the run was rerun or left cancelled, for the log. It holds only run numbers, not text of the pull request.</param>
public sealed record CancelledRunOutcome(bool Rerun, string Reason);
