using SharedKernel.Idempotency;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Finalizes the exact approved revision identified by a host-authorized operator.</summary>
/// <param name="RevisionId">The revision to finalize.</param>
/// <param name="ExpectedVersion">The observed lineage concurrency token.</param>
/// <param name="Reviewed">The approved review revision.</param>
/// <param name="ActorPseudonym">The host-derived pseudonym of the authorized operator.</param>
/// <param name="CorrelationId">The correlation identifier recorded in the audit entries.</param>
/// <param name="IdempotencyKey">The high-entropy key that identifies delivery retries.</param>
public sealed record DocumentFinalizationRequest(
    Guid RevisionId,
    long ExpectedVersion,
    ReviewRevision Reviewed,
    string ActorPseudonym,
    string CorrelationId,
    IdempotencyKey IdempotencyKey)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DocumentFinalizationRequest);
}
