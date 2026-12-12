using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SharedKernel.Idempotency;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Finalizes a revision and commits its audit and idempotency state in the owning EF transaction.</summary>
/// <typeparam name="TContext">The context that owns the document and idempotency state.</typeparam>
/// <typeparam name="TSource">The host's document source model.</typeparam>
/// <param name="context">The context bound to the mediator transaction.</param>
/// <param name="documents">The document store for the same context.</param>
/// <param name="finalizer">The host-configured artifact finalizer.</param>
/// <param name="idempotency">The idempotency store bound to the same context.</param>
/// <param name="clock">The clock for operation and idempotency timestamps.</param>
/// <exception cref="ArgumentNullException">Thrown when a required dependency is null.</exception>
public sealed class FinalizeDocumentRevisionHandler<TContext, TSource>(
    TContext context,
    DocumentWorkflowStore<TContext> documents,
    DocumentFinalizer<TSource> finalizer,
    IIdempotencyStore idempotency,
    TimeProvider clock)
    where TContext : DbContext
    where TSource : notnull
{
    private static readonly IdempotencyScope Scope = IdempotencyScope.From("document-workflow.finalize.v2");
    private readonly TContext dbContext = context ?? throw new ArgumentNullException(nameof(context));
    private readonly DocumentWorkflowStore<TContext> store = documents ?? throw new ArgumentNullException(nameof(documents));
    private readonly DocumentFinalizer<TSource> artifactFinalizer = finalizer ?? throw new ArgumentNullException(nameof(finalizer));
    private readonly IIdempotencyStore idempotencyStore = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
    private readonly TimeProvider timeProvider = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>Processes an authorized finalization request or replays its committed receipt.</summary>
    /// <param name="request">The authorized command.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The committed finalization information or a typed failure.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when there is no active EF transaction.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the operation is canceled.</exception>
    public async ValueTask<Result<DocumentFinalizationReceipt>> Handle(DocumentFinalizationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();

        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Document finalization requires an active EF transaction.");
        }

        if (request.RevisionId == Guid.Empty || request.ExpectedVersion is <= 0 or long.MaxValue || request.Reviewed is null ||
            !IsBounded(request.ActorPseudonym) || !IsBounded(request.CorrelationId) || request.IdempotencyKey == default)
        {
            return Result.Invalid<DocumentFinalizationReceipt>("The finalization command is incomplete.", "command",
                "Supply the revision, approval, operator, correlation, and idempotency key.");
        }

        var loaded = await store.LoadByRevision(request.RevisionId, ct).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.ConvertError<PersistedDocumentLineage, DocumentFinalizationReceipt>();
        }

        var operation = new IdempotencyOperation(Scope, IdempotencyKey.From(Hash(request.IdempotencyKey.Value)));
        var owner = loaded.Value.Lineage.Id.ToString("N");
        var fingerprint = Hash(FormattableString.Invariant(
            $"{request.RevisionId:N}|{request.ExpectedVersion}|{request.Reviewed.Number}|{request.Reviewed.ContentHash}|{request.ActorPseudonym}"));
        var started = await idempotencyStore.TryStart(operation, timeProvider.GetUtcNow(), lockDuration: null, retentionOwner: owner, ct)
            .ConfigureAwait(false);
        if (!started.Started)
        {
            return await Replay(request, started.ExistingEntry, fingerprint, ct).ConfigureAwait(false);
        }

        var persisted = loaded.Value;
        if (persisted.Version != request.ExpectedVersion)
        {
            return Result<DocumentFinalizationReceipt>.FromError(
                new ResultError("The document lineage changed. Reload it and try again.", ResultErrorCodes.ConcurrencyConflict));
        }

        var lineage = persisted.Lineage;
        var operationContext = new DocumentOperationContext(request.ActorPseudonym, request.CorrelationId, timeProvider.GetUtcNow());
        var finalized = await artifactFinalizer.FinalizeRevision(lineage, request.RevisionId, request.Reviewed, operationContext, ct)
            .ConfigureAwait(false);
        if (finalized.IsFailure)
        {
            return finalized.ConvertError<DocumentRevision, DocumentFinalizationReceipt>();
        }

        var version = persisted.Version;
        if (lineage.PendingAuditEntries.Count > 0)
        {
            var saved = await store.Save(lineage, request.ExpectedVersion, ct).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                return saved.ConvertError<PersistedDocumentLineage, DocumentFinalizationReceipt>();
            }

            version = saved.Value.Version;
        }

        await idempotencyStore.Complete(operation, timeProvider.GetUtcNow(), fingerprint, ct).ConfigureAwait(false);
        return Result.Ok(CreateReceipt(finalized.Value, version));
    }

    private async ValueTask<Result<DocumentFinalizationReceipt>> Replay(
        DocumentFinalizationRequest request, IdempotencyEntry? entry, string fingerprint, CancellationToken ct)
    {
        if (entry is not { State: IdempotencyEntryState.Completed } ||
            !string.Equals(entry.ResultFingerprint, fingerprint, StringComparison.Ordinal))
        {
            return Result.Conflict<DocumentFinalizationReceipt>("The idempotency key belongs to another or unfinished request.");
        }

        var loaded = await store.LoadByRevision(request.RevisionId, ct).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.ConvertError<PersistedDocumentLineage, DocumentFinalizationReceipt>();
        }

        var revision = loaded.Value.Lineage.GetRevision(request.RevisionId);
        return loaded.Value.Version > request.ExpectedVersion && revision is { Artifact: not null } &&
            revision.Review.Revision == request.Reviewed
            ? Result.Ok(CreateReceipt(revision, request.ExpectedVersion + 1))
            : Result.Conflict<DocumentFinalizationReceipt>("The committed artifact could not be recovered.");
    }

    private static DocumentFinalizationReceipt CreateReceipt(DocumentRevision revision, long version) =>
        new(revision.LineageId, revision.Id, revision.Number, version, revision.Artifact!.Reference);

    private static bool IsBounded(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128;

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
