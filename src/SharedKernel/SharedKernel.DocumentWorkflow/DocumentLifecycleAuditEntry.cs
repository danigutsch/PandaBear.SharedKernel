using SharedKernel.AuditTrail;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Records one lifecycle operation as metadata, without document content.</summary>
/// <param name="LineageId">The document lineage.</param>
/// <param name="RevisionId">The revision the operation changed.</param>
/// <param name="RevisionNumber">The number of that revision within its lineage, or zero when the lineage does not hold it.</param>
/// <param name="Operation">The lifecycle operation.</param>
/// <param name="ActorPseudonym">The pseudonym of the authorized actor.</param>
/// <param name="CorrelationId">The opaque identifier of the request or job.</param>
/// <param name="ReasonCode">The host-defined review, void or discard reason, when the operation has one.</param>
/// <param name="OccurredAtUtc">The UTC time of the operation.</param>
public sealed record DocumentLifecycleAuditEntry(
    Guid LineageId,
    Guid RevisionId,
    int RevisionNumber,
    DocumentLifecycleOperation Operation,
    string ActorPseudonym,
    string CorrelationId,
    string? ReasonCode,
    DateTime OccurredAtUtc) : IAuditTrailEntry
{
    /// <inheritdoc />
    public override string ToString() => nameof(DocumentLifecycleAuditEntry);
}
