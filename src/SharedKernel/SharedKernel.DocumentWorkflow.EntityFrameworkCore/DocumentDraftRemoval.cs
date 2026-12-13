using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;
using SharedKernel.DispositionHold;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Deletes unfinalized revisions in the unit of work of <see cref="DocumentWorkflowStore{TContext}"/>.</summary>
/// <typeparam name="TContext">The context whose migrations own the document workflow tables.</typeparam>
/// <param name="dbContext">The EF unit of work.</param>
/// <param name="parser">The configured database provider's conflict parser.</param>
/// <param name="auditSink">The audit sink that stages entries in the same unit of work.</param>
internal sealed class DocumentDraftRemoval<TContext>(
    TContext dbContext, IConstraintViolationParser parser, IAuditTrailSink<DocumentLifecycleAuditEntry> auditSink)
    where TContext : DbContext
{
    /// <summary>Deletes one batch of expired drafts outside held lineages and stages a purge audit entry for each.</summary>
    public async ValueTask<Result<DocumentDraftPurgeResult>> Purge(
        DateTimeOffset now, int batchSize, IDispositionHoldGuard holds, string holdScopeKind, DocumentOperationContext operation,
        CancellationToken ct)
    {
        var expired = dbContext.Set<DocumentRevisionRow>().AsNoTracking()
            .Where(revision => revision.FinalizedAt == null && revision.RetentionExpiresAt <= now);
        var held = new HashSet<Guid>();
        DraftKey[] purgeable;
        do
        {
            var page = await ReadPage(expired, held, batchSize, ct).ConfigureAwait(false);
            if (page.Length == 0)
            {
                purgeable = [];
                break;
            }

            held.UnionWith(await FindHeld(LineagesOf(page), holds, holdScopeKind, now, ct).ConfigureAwait(false));
            purgeable = [.. page.Where(draft => !held.Contains(draft.LineageId))];
        }
        while (purgeable.Length == 0);

        var heldCount = held.Count == 0
            ? 0
            : await expired.CountAsync(revision => held.Contains(revision.LineageId), ct).ConfigureAwait(false);
        var removed = await Remove(
            purgeable, revision => revision.RetentionExpiresAt <= now, DocumentLifecycleOperation.PurgeDraft, null, operation, ct)
            .ConfigureAwait(false);
        return removed.IsFailure
            ? removed.ConvertError<int, DocumentDraftPurgeResult>()
            : Result.Ok(new DocumentDraftPurgeResult(removed.Value, heldCount));
    }

    /// <summary>Deletes the unfinalized revisions among the given ones and stages a discard audit entry for each.</summary>
    public async ValueTask<Result<int>> Discard(
        IReadOnlyCollection<Guid> revisionIds, string reasonCode, DocumentOperationContext operation, CancellationToken ct)
    {
        var drafts = await dbContext.Set<DocumentRevisionRow>().AsNoTracking()
            .Where(revision => revisionIds.Contains(revision.Id) && revision.FinalizedAt == null)
            .Select(static revision => new DraftKey(revision.Id, revision.LineageId)).ToArrayAsync(ct).ConfigureAwait(false);
        return await Remove(drafts, static _ => true, DocumentLifecycleOperation.DiscardDraft, reasonCode, operation, ct).ConfigureAwait(false);
    }

    private static async ValueTask<DraftKey[]> ReadPage(
        IQueryable<DocumentRevisionRow> expired, HashSet<Guid> held, int batchSize, CancellationToken ct) =>
        await expired.Where(revision => !held.Contains(revision.LineageId))
            .OrderBy(static revision => revision.RetentionExpiresAt).ThenBy(static revision => revision.Id).Take(batchSize)
            .Select(static revision => new DraftKey(revision.Id, revision.LineageId)).ToArrayAsync(ct).ConfigureAwait(false);

    private static Guid[] LineagesOf(DraftKey[] drafts) =>
        [.. drafts.Select(static draft => draft.LineageId).Distinct().Order()];

    private static async ValueTask<IEnumerable<Guid>> FindHeld(
        Guid[] lineageIds, IDispositionHoldGuard holds, string kind, DateTimeOffset now, CancellationToken ct)
    {
        var decision = await holds.Check([.. lineageIds.Select(id => DocumentLineageHoldScope.For(kind, id))], now, ct).ConfigureAwait(false);
        var held = new List<Guid>();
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

    private async ValueTask<Result<int>> Remove(
        DraftKey[] drafts, Func<DocumentRevisionRow, bool> stillDue, DocumentLifecycleOperation operation, string? reasonCode,
        DocumentOperationContext context, CancellationToken ct)
    {
        var selected = drafts.Select(static draft => draft.Id).ToHashSet();
        var removed = 0;
        var lineageIds = LineagesOf(drafts);
        var rows = await dbContext.Set<DocumentLineageRow>().Include(static lineage => lineage.Revisions)
            .Where(lineage => lineageIds.Contains(lineage.Id)).ToListAsync(ct).ConfigureAwait(false);
        foreach (var row in rows)
        {
            foreach (var revision in row.Revisions.Where(revision =>
                selected.Contains(revision.Id) && revision.FinalizedAt is null && stillDue(revision)).ToArray())
            {
                row.Revisions.Remove(revision);
                dbContext.Remove(revision);
                removed++;
                await auditSink.Append(new DocumentLifecycleAuditEntry(
                    row.Id, revision.Id, revision.Number, operation, context.ActorPseudonym, context.CorrelationId, reasonCode,
                    context.OccurredAt.UtcDateTime), ct).ConfigureAwait(false);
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
        return saved.IsFailure ? saved.ConvertError<int>() : Result.Ok(removed);
    }

    private readonly record struct DraftKey(Guid Id, Guid LineageId);
}
