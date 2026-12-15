using Microsoft.EntityFrameworkCore;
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
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="artifact"/> is <see langword="null"/>.</exception>
    public async ValueTask<Result<string>> Write(DocumentArtifactWrite artifact, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        ct.ThrowIfCancellationRequested();

        var bodies = dbContext.Set<DocumentArtifactBodyRow>();
        if (bodies.Local.Any(body => body.RevisionId == artifact.RevisionId)
            || await bodies.AsNoTracking().AnyAsync(body => body.RevisionId == artifact.RevisionId, ct).ConfigureAwait(false))
        {
            return Result.Conflict<string>("An artifact is already stored for the revision.");
        }

        _ = bodies.Add(new DocumentArtifactBodyRow(artifact.RevisionId, artifact.Content.Span));
        return Result.Ok(artifact.RevisionId.ToString("N"));
    }
}
