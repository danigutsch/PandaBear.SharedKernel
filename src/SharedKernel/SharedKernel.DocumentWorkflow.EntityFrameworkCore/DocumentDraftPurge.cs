using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;
using SharedKernel.DispositionHold;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Deletes expired unfinalized revisions in the unit of work of <see cref="DocumentWorkflowStore{TContext}"/>.</summary>
/// <typeparam name="TContext">The context whose migrations own the document workflow tables.</typeparam>
/// <param name="dbContext">The EF unit of work with an active transaction.</param>
/// <param name="parser">The configured database provider's conflict parser.</param>
/// <param name="auditSink">The audit sink that stages entries in the same unit of work.</param>
internal sealed class DocumentDraftPurge<TContext>(
    TContext dbContext, IConstraintViolationParser parser, IAuditTrailSink<DocumentLifecycleAuditEntry> auditSink)
    where TContext : DbContext
{
    /// <summary>Deletes one batch of expired drafts outside held lineages and stages a purge audit entry for each.</summary>
    public async ValueTask<Result<DocumentDraftPurgeResult>> Run(
        DateTimeOffset now, int batchSize, IDispositionHoldGuard holds, string holdScopeKind, DocumentOperationContext operation,
        CancellationToken ct)
    {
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

        var saved = await DocumentWorkflowSave.Run(dbContext, parser, ct).ConfigureAwait(false);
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
}
