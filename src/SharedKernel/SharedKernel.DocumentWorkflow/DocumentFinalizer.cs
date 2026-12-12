using SharedKernel.DocumentRendering;
using SharedKernel.Results;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Renders and stores the artifact of an approved revision through host-supplied ports, then seals the revision.</summary>
/// <typeparam name="TSource">The application's source model.</typeparam>
public sealed class DocumentFinalizer<TSource>
    where TSource : notnull
{
    private readonly DocumentGenerator<TSource> generator;
    private readonly IDocumentRenderer renderer;
    private readonly IDocumentArtifactStore store;
    private readonly DocumentFinalizerOptions options;

    /// <summary>Creates a finalizer with an explicit artifact format, provenance and size policy.</summary>
    /// <param name="generator">The source and template used to check current provenance.</param>
    /// <param name="renderer">The deterministic renderer for the selected format.</param>
    /// <param name="store">The immutable artifact store.</param>
    /// <param name="options">The artifact format, provenance and size limit.</param>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    public DocumentFinalizer(
        DocumentGenerator<TSource> generator, IDocumentRenderer renderer, IDocumentArtifactStore store, DocumentFinalizerOptions options)
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(options);
        this.generator = generator;
        this.renderer = renderer;
        this.store = store;
        this.options = options;
    }

    /// <summary>Seals a revision after durably storing the exact approved renderer output.</summary>
    /// <param name="lineage">The lineage that owns the revision.</param>
    /// <param name="revisionId">The revision to finalize.</param>
    /// <param name="reviewed">The approval version identified by the command.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The finalized revision, also when it was already finalized from the same approval, or a failure that leaves the
    /// lineage unchanged.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
    /// <remarks>The host persists the lineage with its concurrency guard. Superseded attempts may leave unreferenced artifacts for host cleanup.</remarks>
    public async ValueTask<Result<DocumentRevision>> FinalizeRevision(
        DocumentLineage lineage, Guid revisionId, ReviewRevision reviewed, DocumentOperationContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(reviewed);
        ArgumentNullException.ThrowIfNull(context);
        ct.ThrowIfCancellationRequested();
        if (lineage.GetRevision(revisionId) is { IsFinalized: true } finalized && finalized.Review.Revision == reviewed)
        {
            return Result.Ok(finalized);
        }

        var sealable = lineage.CheckSealable(revisionId, reviewed);
        if (sealable.IsFailure)
        {
            return sealable;
        }

        var revision = sealable.Value;
        var origin = await generator.ReadCurrentOrigin(revision.Origin.SourceId, ct).ConfigureAwait(false);
        if (origin.IsFailure)
        {
            return origin.ConvertError<DocumentOrigin, DocumentRevision>();
        }

        var freshness = revision.CheckOrigin(origin.Value);
        if (freshness.IsFailure)
        {
            return freshness.ConvertError<DocumentRevision>();
        }

        ct.ThrowIfCancellationRequested();
        var content = renderer.Render(revision.Content.ToRenderRequest());
        ct.ThrowIfCancellationRequested();
        if (content.Length == 0 || content.Length > options.MaximumArtifactBytes)
        {
            return Result.Invalid<DocumentRevision>("The rendered artifact is outside the permitted size.",
                "artifact", "Supply a non-empty artifact within the configured size limit.");
        }

        var name = $"document-{revision.Id:N}-r{revision.Number}{options.FileExtension}";
        var write = new DocumentArtifactWrite(revision, name, options.MediaType, content);
        var stored = await store.Write(write, ct).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.ConvertError<string, DocumentRevision>();
        }

        if (!DocumentIdentifier.IsBounded(stored.Value, DocumentArtifact.MaximumReferenceLength))
        {
            return Result.Error<DocumentRevision>("The artifact store did not return a usable private handle.");
        }

        ct.ThrowIfCancellationRequested();
        var current = await generator.ReadCurrentOrigin(revision.Origin.SourceId, ct).ConfigureAwait(false);
        if (current.IsFailure)
        {
            return current.ConvertError<DocumentOrigin, DocumentRevision>();
        }

        var artifact = new DocumentArtifact(
            stored.Value, name, content.Length, write.Sha256, options.MediaType, options.RendererVersion, options.RetentionPolicyId);
        var sealedRevision = lineage.Seal(revisionId, reviewed, artifact, current.Value, context);
        return sealedRevision.IsFailure ? sealedRevision.ConvertError<DocumentRevision>() : Result.Ok(revision);
    }
}
