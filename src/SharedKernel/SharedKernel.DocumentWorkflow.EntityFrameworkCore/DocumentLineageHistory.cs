namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Checks that a save extends the stored lineage history instead of rewriting it.</summary>
internal static class DocumentLineageHistory
{
    /// <summary>Returns whether the candidate keeps every stored revision, its provenance, evidence and sealed state.</summary>
    public static bool Preserves(DocumentLineage stored, DocumentLineage candidate)
    {
        if (candidate.Id != stored.Id || candidate.SourceId != stored.SourceId || candidate.HighestRevision < stored.HighestRevision ||
            candidate.HighestFinalizedRevision < stored.HighestFinalizedRevision)
        {
            return false;
        }

        foreach (var before in stored.Revisions)
        {
            var after = candidate.GetRevision(before.Id);
            if (after is null || !Preserves(before, after))
            {
                return false;
            }
        }

        return candidate.Revisions.All(revision => stored.GetRevision(revision.Id) is not null || revision.Number > stored.HighestRevision);
    }

    private static bool Preserves(DocumentRevision before, DocumentRevision after)
    {
        if (after.Number != before.Number || after.ReplacesRevisionId != before.ReplacesRevisionId || after.Origin != before.Origin ||
            after.CreatedAt != before.CreatedAt || !PreservesReview(before, after))
        {
            return false;
        }

        return before.Status switch
        {
            DocumentLifecycleStatus.Finalized => SealedUnchanged(before, after) &&
                after.Status is DocumentLifecycleStatus.Finalized or DocumentLifecycleStatus.Superseded or DocumentLifecycleStatus.Voided,
            DocumentLifecycleStatus.Superseded or DocumentLifecycleStatus.Voided =>
                SealedUnchanged(before, after) && after.Status == before.Status && after.VoidReason == before.VoidReason,
            _ => after.Status != DocumentLifecycleStatus.DraftGenerated || before.Status == DocumentLifecycleStatus.DraftGenerated,
        };
    }

    private static bool SealedUnchanged(DocumentRevision before, DocumentRevision after) =>
        after.Artifact == before.Artifact && after.FinalizedAt == before.FinalizedAt && after.Review.Revision == before.Review.Revision;

    private static bool PreservesReview(DocumentRevision before, DocumentRevision after)
    {
        var previous = before.Review.Snapshot();
        var current = after.Review.Snapshot();
        return (current.Revision == previous.Revision || current.Revision.Number > previous.Revision.Number) &&
            previous.Lanes.SequenceEqual(current.Lanes, StringComparer.Ordinal) &&
            current.Evidence.Take(previous.Evidence.Length).SequenceEqual(previous.Evidence);
    }
}
