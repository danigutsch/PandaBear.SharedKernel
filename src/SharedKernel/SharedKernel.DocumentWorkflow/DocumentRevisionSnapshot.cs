using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Supplies the typed state that a host persists for one document revision.</summary>
/// <param name="Id">The revision identity.</param>
/// <param name="LineageId">The lineage identity.</param>
/// <param name="Number">The revision number within the lineage.</param>
/// <param name="ReplacesRevisionId">The revision this one replaced, or null for the first revision.</param>
/// <param name="Origin">The captured source and template provenance.</param>
/// <param name="Content">The structured content, staff overrides and branding.</param>
/// <param name="Review">The ordered review evidence.</param>
/// <param name="Status">The stored lifecycle state.</param>
/// <param name="CreatedAt">When the revision was generated.</param>
/// <param name="UpdatedAt">When the revision last changed.</param>
/// <param name="RetentionExpiresAt">When the unfinalized revision becomes eligible for purge, or null once finalized.</param>
/// <param name="FinalizedAt">When the revision was finalized, or null.</param>
/// <param name="Artifact">The provenance of the finalized artifact, or null.</param>
/// <param name="VoidReason">The host-defined reason recorded when the revision was voided, or null.</param>
public sealed record DocumentRevisionSnapshot(
    Guid Id,
    Guid LineageId,
    int Number,
    Guid? ReplacesRevisionId,
    DocumentOrigin Origin,
    DocumentContent Content,
    ReviewHistorySnapshot Review,
    DocumentLifecycleStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? RetentionExpiresAt,
    DateTimeOffset? FinalizedAt,
    DocumentArtifact? Artifact,
    string? VoidReason)
{
    /// <summary>Returns a diagnostic representation without private content.</summary>
    /// <returns>The redacted representation.</returns>
    public override string ToString() => $"{nameof(DocumentRevisionSnapshot)} [redacted]";
}
