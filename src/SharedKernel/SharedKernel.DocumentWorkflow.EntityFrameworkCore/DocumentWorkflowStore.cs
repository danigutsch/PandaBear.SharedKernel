using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;
using SharedKernel.BuildingBlocks;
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
    TContext context, IUniqueViolationParser violationParser, IAuditTrailSink<DocumentLifecycleAuditEntry> auditTrail)
    where TContext : DbContext
{
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));
    private readonly IUniqueViolationParser parser = violationParser ?? throw new ArgumentNullException(nameof(violationParser));
    private readonly IAuditTrailSink<DocumentLifecycleAuditEntry> auditSink = auditTrail ?? throw new ArgumentNullException(nameof(auditTrail));

    /// <summary>Loads and validates a lineage with all of its revisions.</summary>
    /// <param name="lineageId">The lineage identity.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lineage and its concurrency token, not found, or invalid for inconsistent stored state.</returns>
    public async ValueTask<Result<PersistedDocumentLineage>> Load(Guid lineageId, CancellationToken ct)
    {
        var row = await dbContext.Set<DocumentLineageRow>().AsNoTracking().Include(lineage => lineage.Revisions)
            .SingleOrDefaultAsync(lineage => lineage.Id == lineageId, ct).ConfigureAwait(false);
        return row is null ? LineageNotFound() : Restore(row);
    }

    /// <summary>Loads and validates the lineage that owns a revision.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lineage and its concurrency token, not found, or invalid for inconsistent stored state.</returns>
    public async ValueTask<Result<PersistedDocumentLineage>> LoadByRevision(Guid revisionId, CancellationToken ct)
    {
        var lineageId = await dbContext.Set<DocumentRevisionRow>().AsNoTracking().Where(revision => revision.Id == revisionId)
            .Select(static revision => (Guid?)revision.LineageId).SingleOrDefaultAsync(ct).ConfigureAwait(false);
        return lineageId is null ? LineageNotFound() : await Load(lineageId.Value, ct).ConfigureAwait(false);
    }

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
            return Stale<PersistedDocumentLineage>();
        }

        var stored = Restore(row);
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
    /// Deletes one batch of unfinalized revisions whose retention expired, except in lineages that a disposition hold
    /// restrains, and records a purge audit entry for each deleted revision.
    /// </summary>
    /// <param name="now">The time of the purge.</param>
    /// <param name="batchSize">The maximum number of expired revisions to consider.</param>
    /// <param name="holds">The disposition hold guard of the same unit of work.</param>
    /// <param name="holdScopeKind">The scope kind under which the host places holds on lineages; see <see cref="DocumentLineageHoldScope"/>.</param>
    /// <param name="operation">The actor and correlation of the purge.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The purge counts, or a concurrency conflict when a lineage changed during the purge.</returns>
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

        var expired = await dbContext.Set<DocumentRevisionRow>().AsNoTracking()
            .Where(revision => revision.FinalizedAt == null && revision.RetentionExpiresAt <= now)
            .OrderBy(static revision => revision.RetentionExpiresAt).ThenBy(static revision => revision.Id).Take(batchSize)
            .Select(static revision => new { revision.Id, revision.LineageId }).ToListAsync(ct).ConfigureAwait(false);
        if (expired.Count == 0)
        {
            return Result.Ok(new DocumentDraftPurgeResult(0, 0));
        }

        var lineageIds = expired.Select(static revision => revision.LineageId).Distinct().Order().ToArray();
        var held = await FindHeld(lineageIds, holds, holdScopeKind, now, ct).ConfigureAwait(false);
        var purgeable = expired.Where(revision => !held.Contains(revision.LineageId)).Select(static revision => revision.Id).ToHashSet();
        var purged = 0;
        foreach (var lineageId in lineageIds.Where(id => !held.Contains(id)))
        {
            var row = await dbContext.Set<DocumentLineageRow>().Include(lineage => lineage.Revisions)
                .SingleAsync(lineage => lineage.Id == lineageId, ct).ConfigureAwait(false);
            foreach (var revision in row.Revisions.Where(revision =>
                purgeable.Contains(revision.Id) && revision.FinalizedAt is null && revision.RetentionExpiresAt <= now).ToArray())
            {
                row.Revisions.Remove(revision);
                dbContext.Remove(revision);
                purged++;
                await auditSink.Append(new DocumentLifecycleAuditEntry(
                    lineageId, revision.Id, revision.Number, DocumentLifecycleOperation.PurgeDraft, operation.ActorPseudonym,
                    operation.CorrelationId, null, operation.OccurredAt.UtcDateTime), ct).ConfigureAwait(false);
            }

            if (row.Revisions.Count == 0)
            {
                dbContext.Remove(row);
            }
            else
            {
                row.Touch();
            }
        }

        var saved = await Save(ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ConvertError<DocumentDraftPurgeResult>()
            : Result.Ok(new DocumentDraftPurgeResult(purged, expired.Count - purgeable.Count));
    }

    private static async ValueTask<HashSet<Guid>> FindHeld(
        Guid[] lineageIds, IDispositionHoldGuard holds, string kind, DateTimeOffset now, CancellationToken ct)
    {
        var decision = await holds.Check([.. lineageIds.Select(id => DocumentLineageHoldScope.For(kind, id))], now, ct).ConfigureAwait(false);
        var held = new HashSet<Guid>();
        if (decision.IsClear)
        {
            return held;
        }

        foreach (var lineageId in lineageIds)
        {
            var single = await holds.Check([DocumentLineageHoldScope.For(kind, lineageId)], now, ct).ConfigureAwait(false);
            if (!single.IsClear)
            {
                held.Add(lineageId);
            }
        }

        return held;
    }

    private static Result<PersistedDocumentLineage> Restore(DocumentLineageRow row)
    {
        if (row.Version <= 0)
        {
            return DocumentRevisionRow.InvalidState<PersistedDocumentLineage>();
        }

        var snapshot = row.ToSnapshot();
        if (snapshot is null)
        {
            return DocumentRevisionRow.InvalidState<PersistedDocumentLineage>();
        }

        var restored = DocumentLineage.Restore(snapshot);
        return restored.IsFailure
            ? restored.ConvertError<DocumentLineage, PersistedDocumentLineage>()
            : Result.Ok(new PersistedDocumentLineage(restored.Value, row.Version));
    }

    private async ValueTask<Result<PersistedDocumentLineage>> Commit(DocumentLineage lineage, DocumentLineageRow row, CancellationToken ct)
    {
        foreach (var entry in lineage.PendingAuditEntries)
        {
            await auditSink.Append(entry, ct).ConfigureAwait(false);
        }

        var saved = await Save(ct).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.ConvertError<PersistedDocumentLineage>();
        }

        lineage.ClearPendingAuditEntries();
        return Result.Ok(new PersistedDocumentLineage(lineage, row.Version));
    }

    private async ValueTask<Result> Save(CancellationToken ct)
    {
        try
        {
            await dbContext.SaveChangesTranslatingConflicts(parser, ct).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            return Stale<bool>().ConvertError();
        }
        catch (UniqueConstraintViolationException exception) when (exception.Rule is
            DocumentWorkflowDbContextConfiguration<TContext>.RevisionNumberRule or DocumentWorkflowDbContextConfiguration<TContext>.ReplacementRule)
        {
            return Stale<bool>().ConvertError();
        }
    }

    private static Result<PersistedDocumentLineage> LineageNotFound() =>
        Result.NotFound<PersistedDocumentLineage>("The document lineage was not found.");

    private static Result<T> Stale<T>()
        where T : notnull =>
        Result<T>.FromError(new ResultError("The document lineage changed. Reload it and try again.", ResultErrorCodes.ConcurrencyConflict));
}
