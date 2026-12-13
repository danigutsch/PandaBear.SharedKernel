using Microsoft.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Reads stored document lineages, and describes them for queries without opening their content.</summary>
/// <typeparam name="TContext">The context that maps the document workflow tables.</typeparam>
/// <param name="context">The EF context to read from; a read-only context is enough.</param>
/// <exception cref="ArgumentNullException">Thrown when the context is null.</exception>
public sealed class DocumentWorkflowReader<TContext>(TContext context)
    where TContext : DbContext
{
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>Gets the stored lineages for composition into host queries.</summary>
    public IQueryable<DocumentLineageRecord> Lineages => dbContext.Set<DocumentLineageRow>().AsNoTracking()
        .Select(static row => new DocumentLineageRecord
        {
            Id = row.Id,
            SourceId = row.SourceId,
            HighestRevision = row.HighestRevision,
            HighestFinalizedRevision = row.HighestFinalizedRevision,
            RegenerationRequiredRevisionId = row.RegenerationRequiredRevisionId,
            Version = row.Version,
        });

    /// <summary>Gets the stored revisions for composition into host queries.</summary>
    public IQueryable<DocumentRevisionRecord> Revisions => dbContext.Set<DocumentRevisionRow>().AsNoTracking()
        .Select(static row => new DocumentRevisionRecord
        {
            Id = row.Id,
            LineageId = row.LineageId,
            Number = row.Number,
            ReplacesRevisionId = row.ReplacesRevisionId,
            Status = row.Status,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            RetentionExpiresAt = row.RetentionExpiresAt,
            FinalizedAt = row.FinalizedAt,
            ArtifactName = row.ArtifactName,
            ArtifactLength = row.ArtifactLength,
            ArtifactSha256 = row.ArtifactSha256,
        });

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

    /// <summary>Reconstructs the lineage of a stored row, or returns invalid for inconsistent state.</summary>
    internal static Result<PersistedDocumentLineage> Restore(DocumentLineageRow row)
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

    private static Result<PersistedDocumentLineage> LineageNotFound() =>
        Result.NotFound<PersistedDocumentLineage>("The document lineage was not found.");
}
