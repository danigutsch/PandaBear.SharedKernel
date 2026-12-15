using Microsoft.EntityFrameworkCore;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Reads sealed artifact bytes only when they match the integrity metadata of an eligible revision.</summary>
/// <typeparam name="TContext">The context that owns the document workflow tables.</typeparam>
/// <param name="context">The context that holds the workflow and the artifact bodies.</param>
public sealed class DocumentArtifactReader<TContext>(TContext context)
    where TContext : DbContext
{
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));
    private readonly DocumentWorkflowReader<TContext> reader = new(context);

    /// <summary>Reads the bytes of a finalized revision.</summary>
    /// <param name="revisionId">The revision.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The bytes, or <see langword="null"/> when the revision is not finalized, has no body, or the body does not match its recorded length and SHA-256.</returns>
    public async ValueTask<byte[]?> ReadFinalized(Guid revisionId, CancellationToken ct) =>
        await Read(revisionId, reader.Revisions.Where(revision => revision.Status == DocumentLifecycleStatus.Finalized), ct).ConfigureAwait(false);

    /// <summary>Reads the bytes of a revision among the given eligible ones, such as the finalized revisions of one kind of document.</summary>
    /// <param name="revisionId">The revision.</param>
    /// <param name="eligibleRevisions">The revisions whose artifacts a caller may read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The bytes, or <see langword="null"/> when the revision is not eligible, has no body, or the body does not match its recorded length and SHA-256.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="eligibleRevisions"/> is <see langword="null"/>.</exception>
    public async ValueTask<byte[]?> Read(Guid revisionId, IQueryable<DocumentRevisionRecord> eligibleRevisions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(eligibleRevisions);

        var artifact = await (
            from body in dbContext.Set<DocumentArtifactBodyRow>().AsNoTracking()
            join revision in eligibleRevisions on body.RevisionId equals revision.Id
            where body.RevisionId == revisionId
                && revision.ArtifactLength > 0
                && revision.ArtifactLength == body.Content.Length
                && revision.ArtifactSha256 != null
            select new { body.Content, revision.ArtifactSha256 })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (artifact is null)
        {
            return null;
        }

        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(artifact.Content));
        return string.Equals(digest, artifact.ArtifactSha256, StringComparison.Ordinal) ? artifact.Content : null;
    }
}
