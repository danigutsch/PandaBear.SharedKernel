namespace SharedKernel.Inventory.Tool;

/// <summary>The result of checking a window: the identifiers proven present, and for every other candidate why not.</summary>
/// <param name="Proven">Candidates all of whose media files are on the server.</param>
/// <param name="Gaps">For each candidate, the reasons it is not proven; empty for a proven one.</param>
internal sealed record ImmichWindowOutcome(IReadOnlyList<string> Proven, IReadOnlyDictionary<string, IReadOnlyList<string>> Gaps);
