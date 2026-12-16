using SharedKernel.Results;

namespace SharedKernel.ContentRights;

/// <summary>Stores content credits and their append-only audit records.</summary>
public interface IContentCreditStore
{
    /// <summary>Gets the credit recorded for a content item.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The credit, or <see langword="null"/> when none is recorded.</returns>
    ValueTask<ContentCredit?> GetCredit(Guid subjectId, CancellationToken ct);

    /// <summary>Saves a credit change together with its audit record, so neither is stored without the other.</summary>
    /// <param name="credit">The changed credit.</param>
    /// <param name="auditRecord">The audit record of the change.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A success, or a conflict that stores nothing when another change of the credit was stored after this one was read.</returns>
    ValueTask<Result> Save(ContentCredit credit, ContentCreditAuditRecord auditRecord, CancellationToken ct);

    /// <summary>Lists the audit records of a content item's credit, oldest first.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The retained audit records.</returns>
    ValueTask<IReadOnlyList<ContentCreditAuditRecord>> ListAudit(Guid subjectId, CancellationToken ct);

    /// <summary>Gets the published credits of the given content items.</summary>
    /// <param name="subjectIds">The content items to look up.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The published credits keyed by content item; items without a published credit are absent.</returns>
    ValueTask<IReadOnlyDictionary<Guid, ContentCredit>> ListPublished(IReadOnlyCollection<Guid> subjectIds, CancellationToken ct);
}
