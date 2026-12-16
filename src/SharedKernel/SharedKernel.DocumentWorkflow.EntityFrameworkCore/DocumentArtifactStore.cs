using Microsoft.EntityFrameworkCore;
using SharedKernel.BuildingBlocks;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>
/// Stores the sealed artifact bytes of a revision in the host context, in the same unit of work as the revision that seals them.
/// </summary>
/// <typeparam name="TContext">The context that owns the document workflow tables.</typeparam>
/// <param name="context">The context that holds the workflow and the artifact bodies.</param>
public sealed class DocumentArtifactStore<TContext>(TContext context) : IDocumentArtifactStore
    where TContext : DbContext
{
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));

    /// <summary>
    /// Stages the bytes in the context and returns the revision identity in N format as the private handle. The bytes are written when
    /// the unit of work that seals the revision saves, so a failed or stale save leaves no body behind.
    /// </summary>
    /// <param name="artifact">The sealed artifact to store.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The handle, or a conflict when a body is already stored for the revision.</returns>
    /// <remarks>
    /// The check for an existing body happens now and the insert when the unit of work saves, so two writers can both stage a body for
    /// the same revision. The one that saves second loses on the body key: the workflow store and the finalization handler report it as
    /// a stale lineage, a concurrency conflict. A host that saves the context itself sees a
    /// <see cref="UniqueConstraintViolationException"/> with the rule
    /// <see cref="DocumentWorkflowSchema.ArtifactBodyRule"/> when it saves with <c>SaveChangesTranslatingConflicts</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="artifact"/> is <see langword="null"/>.</exception>
    public async ValueTask<Result<string>> Write(DocumentArtifactWrite artifact, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        return await Write(artifact.RevisionId, artifact.Content, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Stages the bytes of a revision that the host seals itself and returns the revision identity in N format as the private handle.
    /// The bytes are written when the unit of work that seals the revision saves. Seal the revision with a
    /// <see cref="DocumentArtifact"/> that records the length and lowercase SHA-256 of these bytes and that handle, so the reader accepts
    /// them. The single finalized revision of a lineage stays enforced by the revision, not by the body.
    /// </summary>
    /// <param name="revisionId">The revision that the bytes belong to.</param>
    /// <param name="content">The sealed bytes; the store keeps its own copy.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The handle, an invalid result for an empty revision identity or empty content, or a conflict when a body is already stored for the revision.</returns>
    /// <remarks>
    /// Two writers can both stage a body for the same revision; the one that saves second loses on the body key and is reported as in
    /// the other overload: a stale lineage from the workflow store, or the rule <see cref="DocumentWorkflowSchema.ArtifactBodyRule"/>
    /// from <c>SaveChangesTranslatingConflicts</c>.
    /// </remarks>
    public async ValueTask<Result<string>> Write(Guid revisionId, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (revisionId == Guid.Empty)
        {
            return Result.Invalid<string>("The revision identity is required.", nameof(revisionId), "Supply the identity of the sealed revision.");
        }

        if (content.IsEmpty)
        {
            return Result.Invalid<string>("The artifact body must not be empty.", nameof(content), "Supply the non-empty sealed bytes.");
        }

        var bodies = dbContext.Set<DocumentArtifactBodyRow>();
        if (bodies.Local.Any(body => body.RevisionId == revisionId)
            || await bodies.AsNoTracking().AnyAsync(body => body.RevisionId == revisionId, ct).ConfigureAwait(false))
        {
            return Result.Conflict<string>("An artifact is already stored for the revision.");
        }

        _ = bodies.Add(new DocumentArtifactBodyRow(revisionId, content.Span));
        return Result.Ok(revisionId.ToString("N"));
    }
}
