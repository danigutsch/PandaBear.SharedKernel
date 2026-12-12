using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Generates document lineages and revisions from host-provided source and template ports.</summary>
/// <typeparam name="TSource">The application-owned source model.</typeparam>
public sealed class DocumentGenerator<TSource>
    where TSource : notnull
{
    private readonly IDocumentSource<TSource> source;
    private readonly IDocumentTemplate<TSource> template;
    private readonly TimeSpan draftRetention;

    /// <summary>Creates a generator using the selected source, template and draft retention.</summary>
    /// <param name="source">The source port.</param>
    /// <param name="template">The template port.</param>
    /// <param name="draftRetention">How long an unfinalized revision is kept before it becomes eligible for purge.</param>
    /// <exception cref="ArgumentNullException">Thrown when either port is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the draft retention is not positive.</exception>
    public DocumentGenerator(IDocumentSource<TSource> source, IDocumentTemplate<TSource> template, TimeSpan draftRetention)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(draftRetention, TimeSpan.Zero);
        this.source = source;
        this.template = template;
        this.draftRetention = draftRetention;
    }

    /// <summary>Generates a lineage with its first draft.</summary>
    /// <param name="lineageId">The identity of the document lineage.</param>
    /// <param name="sourceId">The application's source identity.</param>
    /// <param name="lanes">The required human review lanes in order.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lineage, or a source or validation failure.</returns>
    /// <exception cref="ArgumentException">Thrown when the source identifier is empty or the lanes are invalid.</exception>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    public async ValueTask<Result<DocumentLineage>> Generate(
        Guid lineageId, Guid sourceId, IEnumerable<string> lanes, DocumentOperationContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lanes);
        ArgumentNullException.ThrowIfNull(context);
        var prepared = await Prepare(sourceId, ct).ConfigureAwait(false);
        return prepared.Bind(content => DocumentLineage.Create(lineageId, content.Origin, content.Content, lanes, draftRetention, context));
    }

    /// <summary>Generates the next revision of a lineage from current source and template data.</summary>
    /// <param name="lineage">The lineage to extend.</param>
    /// <param name="replacesRevisionId">The revision to replace, in any state, that no other revision has replaced.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new draft, or a source or lifecycle failure.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="OverflowException">Thrown when the next revision number would overflow.</exception>
    public async ValueTask<Result<DocumentRevision>> Regenerate(
        DocumentLineage lineage, Guid replacesRevisionId, DocumentOperationContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(context);
        if (!lineage.CanRegenerate(replacesRevisionId))
        {
            return lineage.GetRevision(replacesRevisionId) is null
                ? Result.NotFound<DocumentRevision>("The document revision does not exist in this lineage.")
                : Result.Conflict<DocumentRevision>("The document revision was already replaced.");
        }

        var prepared = await Prepare(lineage.SourceId, ct).ConfigureAwait(false);
        return prepared.Bind(content => lineage.Regenerate(replacesRevisionId, content.Origin, content.Content, draftRetention, context));
    }

    /// <summary>Reads current provenance to check a review decision or finalization.</summary>
    /// <param name="sourceId">The application's source identity.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The current source and template versions, or the source failure.</returns>
    /// <exception cref="ArgumentException">Thrown when the source identifier is empty.</exception>
    public async ValueTask<Result<DocumentOrigin>> ReadCurrentOrigin(Guid sourceId, CancellationToken ct)
    {
        var read = await ReadSource(sourceId, ct).ConfigureAwait(false);
        return read.Map(snapshot => Describe(sourceId, snapshot.Version));
    }

    private async ValueTask<Result<(DocumentOrigin Origin, DocumentContent Content)>> Prepare(Guid sourceId, CancellationToken ct)
    {
        var read = await ReadSource(sourceId, ct).ConfigureAwait(false);
        return read.Map(snapshot => (Describe(sourceId, snapshot.Version), template.Create(snapshot.Data)));
    }

    private async ValueTask<Result<(string Version, TSource Data)>> ReadSource(Guid sourceId, CancellationToken ct)
    {
        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("A document source identifier is required.", nameof(sourceId));
        }

        return await source.Read(sourceId, ct).ConfigureAwait(false);
    }

    private DocumentOrigin Describe(Guid sourceId, string sourceVersion) =>
        new(sourceId, sourceVersion, template.TemplateId, template.TemplateVersion);
}
