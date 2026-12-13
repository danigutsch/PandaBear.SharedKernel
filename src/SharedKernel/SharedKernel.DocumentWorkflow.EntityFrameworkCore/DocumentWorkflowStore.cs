using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;
using SharedKernel.DispositionHold;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Persists document lineages with an optimistic concurrency token and appends their lifecycle audit entries.</summary>
/// <typeparam name="TContext">The context whose migrations own the document workflow tables.</typeparam>
/// <param name="context">The EF unit of work.</param>
/// <param name="violationParser">The configured database provider's conflict parser.</param>
/// <param name="auditTrail">The audit sink that stages entries in the same unit of work.</param>
/// <exception cref="ArgumentNullException">Thrown when a required dependency is null.</exception>
/// <remarks>
/// Each write appends the pending audit entries of the lineage before it saves the owning context, so a sink that stages
/// entries in the same context commits them with the change. Dispose the unit of work after a failed save before retrying.
/// </remarks>
public sealed class DocumentWorkflowStore<TContext>(
    TContext context, IConstraintViolationParser violationParser, IAuditTrailSink<DocumentLifecycleAuditEntry> auditTrail)
    where TContext : DbContext
{
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));
    private readonly IConstraintViolationParser parser = violationParser ?? throw new ArgumentNullException(nameof(violationParser));
    private readonly IAuditTrailSink<DocumentLifecycleAuditEntry> auditSink = auditTrail ?? throw new ArgumentNullException(nameof(auditTrail));

    /// <summary>Inserts a lineage that holds only its first generated draft.</summary>
    /// <param name="lineage">The new lineage.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lineage and its first concurrency token, or a failure when it is not new or already exists.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the lineage is null.</exception>
    public async ValueTask<Result<PersistedDocumentLineage>> Create(DocumentLineage lineage, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        if (lineage.HighestRevision != 1 || lineage.HighestFinalizedRevision != 0 || lineage.RequiresRegeneration ||
            lineage.Revisions is not [{ Status: DocumentLifecycleStatus.DraftGenerated }])
        {
            return Result.Invalid<PersistedDocumentLineage>(
                "A lineage must begin at its first generated draft.", "lineage", "Create the lineage before reviewing it.");
        }

        if (await dbContext.Set<DocumentLineageRow>().AnyAsync(row => row.Id == lineage.Id, ct).ConfigureAwait(false))
        {
            return Result.Conflict<PersistedDocumentLineage>("The document lineage already exists.");
        }

        var row = new DocumentLineageRow(lineage);
        dbContext.Set<DocumentLineageRow>().Add(row);
        return await Commit(lineage, row, ct).ConfigureAwait(false);
    }

    /// <summary>Saves the lineage when its stored concurrency token still matches the one the caller observed.</summary>
    /// <param name="lineage">The changed lineage.</param>
    /// <param name="expectedVersion">The concurrency token observed when the lineage was loaded.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lineage and its new concurrency token, a concurrency conflict, or invalid when the write would rewrite history.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the lineage is null.</exception>
    public async ValueTask<Result<PersistedDocumentLineage>> Save(DocumentLineage lineage, long expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        var row = await dbContext.Set<DocumentLineageRow>().Include(stored => stored.Revisions)
            .SingleOrDefaultAsync(stored => stored.Id == lineage.Id, ct).ConfigureAwait(false);
        if (row is null || row.Version != expectedVersion)
        {
            return DocumentWorkflowSave.Stale<PersistedDocumentLineage>();
        }

        var stored = DocumentWorkflowReader<TContext>.Restore(row);
        if (stored.IsFailure)
        {
            return stored;
        }

        if (!DocumentLineageHistory.Preserves(stored.Value.Lineage, lineage))
        {
            return Result.Invalid<PersistedDocumentLineage>("The write would alter immutable document history.", "lineage",
                "Keep every revision with its provenance, review evidence and artifact.");
        }

        row.Write(lineage);
        return await Commit(lineage, row, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Discards unfinalized revisions the host selected, such as the drafts of an erasure request, and records a discard audit
    /// entry for each. A lineage left without revisions is deleted. The host checks its disposition holds before the call.
    /// </summary>
    /// <param name="revisionIds">The revisions to discard; finalized and absent revisions are left alone.</param>
    /// <param name="reasonCode">The host-defined reason recorded in the audit entries.</param>
    /// <param name="operation">The actor, correlation and time of the operation.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of discarded revisions, or a concurrency conflict when a lineage changed in between.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the reason code is blank.</exception>
    public async ValueTask<Result<int>> DiscardDrafts(
        IReadOnlyCollection<Guid> revisionIds, string reasonCode, DocumentOperationContext operation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(revisionIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        ArgumentNullException.ThrowIfNull(operation);
        return await new DocumentDraftRemoval<TContext>(dbContext, parser, auditSink)
            .Discard(revisionIds, reasonCode, operation, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes one batch of unfinalized revisions whose retention expired, except in lineages that a disposition hold
    /// restrains, and records a purge audit entry for each deleted revision. Held drafts never fill the batch: while other
    /// expired drafts exist, a purge deletes at least one of them.
    /// </summary>
    /// <param name="now">The time of the purge.</param>
    /// <param name="batchSize">The maximum number of revisions to delete.</param>
    /// <param name="holds">The disposition hold guard of the same unit of work.</param>
    /// <param name="holdScopeKind">The scope kind under which the host places holds on lineages; see <see cref="DocumentLineageHoldScope"/>.</param>
    /// <param name="operation">The actor and correlation of the purge.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of deleted revisions and of the expired revisions found under a hold, or a concurrency conflict when a lineage changed during the purge.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the batch size is not positive.</exception>
    /// <exception cref="ArgumentException">Thrown when the scope kind is not valid.</exception>
    /// <exception cref="InvalidOperationException">Thrown when there is no active EF transaction.</exception>
    /// <exception cref="DispositionHoldStateUnknownException">Thrown when the hold guard cannot decide; nothing is deleted.</exception>
    public async ValueTask<Result<DocumentDraftPurgeResult>> PurgeExpiredDrafts(
        DateTimeOffset now, int batchSize, IDispositionHoldGuard holds, string holdScopeKind, DocumentOperationContext operation,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentNullException.ThrowIfNull(holds);
        ArgumentNullException.ThrowIfNull(operation);
        _ = DocumentLineageHoldScope.For(holdScopeKind, Guid.Empty);
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Purging document drafts requires an active EF transaction.");
        }

        return await new DocumentDraftRemoval<TContext>(dbContext, parser, auditSink)
            .Purge(now, batchSize, holds, holdScopeKind, operation, ct).ConfigureAwait(false);
    }

    private async ValueTask<Result<PersistedDocumentLineage>> Commit(DocumentLineage lineage, DocumentLineageRow row, CancellationToken ct)
    {
        foreach (var entry in lineage.PendingAuditEntries)
        {
            await auditSink.Append(entry, ct).ConfigureAwait(false);
        }

        var saved = await DocumentWorkflowSave.Run(dbContext, parser, ct).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.ConvertError<PersistedDocumentLineage>();
        }

        lineage.ClearPendingAuditEntries();
        return Result.Ok(new PersistedDocumentLineage(lineage, row.Version));
    }
}
