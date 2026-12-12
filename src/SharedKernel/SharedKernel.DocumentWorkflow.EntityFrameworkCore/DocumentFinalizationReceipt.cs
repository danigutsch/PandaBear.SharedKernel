namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Describes a committed finalization without exposing the artifact handle in diagnostics.</summary>
/// <param name="LineageId">The document lineage.</param>
/// <param name="RevisionId">The finalized revision.</param>
/// <param name="RevisionNumber">The finalized revision number.</param>
/// <param name="Version">The lineage concurrency token after finalization.</param>
/// <param name="ArtifactReference">The private artifact handle.</param>
public sealed record DocumentFinalizationReceipt(Guid LineageId, Guid RevisionId, int RevisionNumber, long Version, string ArtifactReference)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DocumentFinalizationReceipt);
}
