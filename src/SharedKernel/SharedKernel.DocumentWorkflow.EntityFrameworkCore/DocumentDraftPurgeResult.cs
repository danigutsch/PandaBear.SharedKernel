namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Reports one batch of expired draft purging.</summary>
/// <param name="Purged">The number of deleted unfinalized revisions.</param>
/// <param name="Held">The number of expired revisions kept because a disposition hold restrains their lineage.</param>
public sealed record DocumentDraftPurgeResult(int Purged, int Held);
