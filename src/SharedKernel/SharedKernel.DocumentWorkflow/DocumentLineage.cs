using SharedKernel.Results;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow;

/// <summary>
/// Owns every revision of one generated document and the lifecycle rules across them: monotonic finalization history,
/// superseding on finalization, regeneration from any revision not yet replaced, and voiding of finalized revisions.
/// </summary>
/// <remarks>
/// Each successful operation records a metadata-only <see cref="DocumentLifecycleAuditEntry"/> in
/// <see cref="PendingAuditEntries"/>, which the host appends to its audit trail in the same unit of work as the change.
/// The host persists the lineage with an optimistic concurrency token; the lineage takes no locks.
/// </remarks>
public sealed class DocumentLineage
{
    private readonly List<DocumentRevision> revisions;
    private readonly List<DocumentLifecycleAuditEntry> pendingAuditEntries = [];

    private DocumentLineage(
        Guid id, Guid sourceId, IEnumerable<DocumentRevision> revisions, int highestRevision, int highestFinalizedRevision,
        Guid? regenerationRequiredRevisionId)
    {
        Id = id;
        SourceId = sourceId;
        this.revisions = [.. revisions.OrderBy(static revision => revision.Number)];
        HighestRevision = highestRevision;
        HighestFinalizedRevision = highestFinalizedRevision;
        RegenerationRequiredRevisionId = regenerationRequiredRevisionId;
    }

    /// <summary>Gets the lineage identity.</summary>
    public Guid Id { get; }

    /// <summary>Gets the application source shared by every revision.</summary>
    public Guid SourceId { get; }

    /// <summary>Gets the highest revision number ever allocated in this lineage.</summary>
    public int HighestRevision { get; private set; }

    /// <summary>Gets the highest revision number that finalization history has reached; it only increases.</summary>
    public int HighestFinalizedRevision { get; private set; }

    /// <summary>
    /// Gets the revision whose finalized artifact a restore could not reproduce, or null. While it is set, that revision
    /// and every older one can no longer be finalized; finalizing a newer revision clears it.
    /// </summary>
    public Guid? RegenerationRequiredRevisionId { get; private set; }

    /// <summary>Gets whether staff must regenerate the document before the lineage can be finalized again.</summary>
    public bool RequiresRegeneration => RegenerationRequiredRevisionId is not null;

    /// <summary>Gets the revisions in revision-number order.</summary>
    public IReadOnlyList<DocumentRevision> Revisions => revisions.AsReadOnly();

    /// <summary>Gets the audit entries of the operations not yet persisted, in the order they happened.</summary>
    public IReadOnlyList<DocumentLifecycleAuditEntry> PendingAuditEntries => pendingAuditEntries.AsReadOnly();

    /// <summary>Creates a lineage with its first generated draft.</summary>
    /// <param name="id">The lineage identity chosen by the host.</param>
    /// <param name="origin">The source and template provenance of the draft.</param>
    /// <param name="content">The generated content, without staff overrides.</param>
    /// <param name="lanes">The required human review lanes in approval order, such as <see cref="DocumentReviewLanes.SingleReviewer"/>.</param>
    /// <param name="draftRetention">How long an unfinalized revision is kept before it becomes eligible for purge.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>The lineage, or an invalid result for an empty identity, incomplete provenance, or content with overrides.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the lane sequence is empty or contains invalid or repeated identifiers.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the draft retention is not positive.</exception>
    public static Result<DocumentLineage> Create(
        Guid id, DocumentOrigin origin, DocumentContent content, IEnumerable<string> lanes, TimeSpan draftRetention,
        DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(lanes);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(draftRetention, TimeSpan.Zero);
        if (id == Guid.Empty)
        {
            return Result.Invalid<DocumentLineage>("A document lineage identifier is required.", "lineage", "Supply a lineage identifier.");
        }

        var generated = CheckGenerated(origin, content);
        if (generated.IsFailure)
        {
            return generated.ConvertError<DocumentLineage>();
        }

        var revision = DocumentRevision.Create(id, origin, content, lanes, context.OccurredAt, context.OccurredAt + draftRetention);
        var lineage = new DocumentLineage(id, origin.SourceId, [revision], 1, 0, null);
        lineage.Record(revision, DocumentLifecycleOperation.Generate, context);
        return Result.Ok(lineage);
    }

    /// <summary>Reconstructs a lineage after validating its complete stored snapshot.</summary>
    /// <param name="snapshot">The stored lineage data.</param>
    /// <returns>The validated lineage, or an invalid result for inconsistent state.</returns>
    public static Result<DocumentLineage> Restore(DocumentLineageSnapshot? snapshot)
    {
        if (snapshot is null || snapshot.Id == Guid.Empty || snapshot.SourceId == Guid.Empty || snapshot.Revisions.IsDefaultOrEmpty ||
            snapshot.HighestRevision <= 0 || snapshot.HighestFinalizedRevision < 0 || snapshot.HighestFinalizedRevision > snapshot.HighestRevision ||
            snapshot.RegenerationRequiredRevisionId == Guid.Empty)
        {
            return InvalidSnapshot();
        }

        var restored = new List<DocumentRevision>(snapshot.Revisions.Length);
        foreach (var revisionSnapshot in snapshot.Revisions)
        {
            var revision = DocumentRevision.Restore(revisionSnapshot);
            if (revision is null || revision.LineageId != snapshot.Id || revision.Origin.SourceId != snapshot.SourceId ||
                revision.Number > snapshot.HighestRevision ||
                (revision.Artifact is not null && revision.Number > snapshot.HighestFinalizedRevision))
            {
                return InvalidSnapshot();
            }

            restored.Add(revision);
        }

        var replaced = restored.Where(static revision => revision.ReplacesRevisionId is not null)
            .Select(static revision => revision.ReplacesRevisionId!.Value).ToArray();
        if (restored.Select(static revision => revision.Id).Distinct().Count() != restored.Count ||
            restored.Select(static revision => revision.Number).Distinct().Count() != restored.Count ||
            replaced.Distinct().Count() != replaced.Length ||
            restored.Count(static revision => revision.IsFinalized) > 1)
        {
            return InvalidSnapshot();
        }

        return Result.Ok(new DocumentLineage(
            snapshot.Id, snapshot.SourceId, restored, snapshot.HighestRevision, snapshot.HighestFinalizedRevision,
            snapshot.RegenerationRequiredRevisionId));
    }

    /// <summary>Captures the lineage and its revisions for durable storage.</summary>
    /// <returns>The typed snapshot.</returns>
    public DocumentLineageSnapshot Snapshot() => new(
        Id, SourceId, HighestRevision, HighestFinalizedRevision, RegenerationRequiredRevisionId,
        [.. revisions.Select(static revision => revision.Snapshot())]);

    /// <summary>Removes the pending audit entries after the host persisted them with the lineage.</summary>
    public void ClearPendingAuditEntries() => pendingAuditEntries.Clear();

    /// <summary>Gets one revision by its identity.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <returns>The revision, or null when the lineage has no such revision.</returns>
    public DocumentRevision? GetRevision(Guid revisionId) => revisions.Find(revision => revision.Id == revisionId);

    /// <summary>Returns whether a revision can be regenerated: no other revision of the lineage replaced it yet.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <returns><see langword="true"/> when the revision exists and has not been replaced.</returns>
    public bool CanRegenerate(Guid revisionId) =>
        GetRevision(revisionId) is not null && !revisions.Exists(revision => revision.ReplacesRevisionId == revisionId);

    /// <summary>
    /// Returns whether a revision must be regenerated instead of finalized: the lineage requires regeneration and the
    /// revision is the marked one or not newer than the finalization history.
    /// </summary>
    /// <param name="revision">A revision of this lineage.</param>
    /// <returns><see langword="true"/> when staff must regenerate the document instead of finalizing this revision.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the revision is null.</exception>
    public bool RequiresRegenerationOf(DocumentRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return RequiresRegeneration && revision.LineageId == Id &&
            (revision.Id == RegenerationRequiredRevisionId || revision.Number <= HighestFinalizedRevision);
    }

    /// <summary>
    /// Generates the next revision from current source data, replacing a revision that has not been replaced yet. The
    /// replaced revision keeps its state, so a finalized revision stays current until the new revision is finalized.
    /// Staff overrides carry over to fields with the same identifier when both are editable and the generated value is unchanged.
    /// </summary>
    /// <param name="replacesRevisionId">The revision to replace, in any state.</param>
    /// <param name="origin">The provenance of the new draft, from the same source.</param>
    /// <param name="content">The generated content, without staff overrides.</param>
    /// <param name="draftRetention">How long the unfinalized revision is kept before it becomes eligible for purge.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>The new draft, or a failure when the revision is absent or already replaced, or the content is invalid.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the draft retention is not positive.</exception>
    /// <exception cref="OverflowException">Thrown when the next revision number would overflow.</exception>
    public Result<DocumentRevision> Regenerate(
        Guid replacesRevisionId, DocumentOrigin origin, DocumentContent content, TimeSpan draftRetention, DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(draftRetention, TimeSpan.Zero);
        var replaced = GetRevision(replacesRevisionId);
        if (replaced is null)
        {
            return RevisionNotFound<DocumentRevision>();
        }

        if (!CanRegenerate(replacesRevisionId))
        {
            return Result.Conflict<DocumentRevision>("The document revision was already replaced.");
        }

        var generated = CheckGenerated(origin, content);
        if (generated.IsFailure)
        {
            return generated.ConvertError<DocumentRevision>();
        }

        if (origin.SourceId != SourceId)
        {
            return Result.Invalid<DocumentRevision>("A regenerated revision must come from the lineage source.", "origin",
                "Generate the revision from the source of the lineage.");
        }

        var revision = replaced.Regenerate(
            checked(HighestRevision + 1), origin, content, context.OccurredAt, context.OccurredAt + draftRetention);
        revisions.Add(revision);
        HighestRevision = revision.Number;
        Record(revision, DocumentLifecycleOperation.Regenerate, context);
        return Result.Ok(revision);
    }

    /// <summary>Starts human review of a generated draft or of a revision returned for changes.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure when the revision is absent or cannot enter review.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the context is null.</exception>
    public Result BeginReview(Guid revisionId, DocumentOperationContext context) =>
        Apply(revisionId, context, DocumentLifecycleOperation.BeginReview, null, revision => revision.BeginReview(context.OccurredAt));

    /// <summary>Sets the staff override of an editable field; a changed value invalidates existing approvals.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="fieldId">The stable field identifier.</param>
    /// <param name="value">The override to render instead of the generated value.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure when the revision or field is absent, the field is read-only, or the revision is sealed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the field identifier is blank.</exception>
    public Result EditField(Guid revisionId, string fieldId, string value, DocumentOperationContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(context);
        var revision = GetRevision(revisionId);
        if (revision is null)
        {
            return RevisionNotFound();
        }

        var edited = revision.EditField(fieldId, value, context.OccurredAt);
        if (edited.IsFailure)
        {
            return edited.ConvertError();
        }

        if (edited.Value)
        {
            Record(revision, DocumentLifecycleOperation.EditField, context);
        }

        return Result.Ok();
    }

    /// <summary>Checks that a revision is in human review, so the host can stop before it reads the sources an approval needs.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <returns>A success when the state permits an approval, or a failure when the revision is absent or not in review.</returns>
    public Result CheckApprovable(Guid revisionId) =>
        GetRevision(revisionId)?.CheckInReview() ?? RevisionNotFound();

    /// <summary>
    /// Checks that a revision is approved, newer than the finalization history and not marked for regeneration, so the host
    /// can stop before it reads the sources and renders the artifact.
    /// </summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <returns>A success when the state permits finalization, or a failure when the revision is absent or cannot be finalized.</returns>
    public Result CheckSealable(Guid revisionId)
    {
        if (GetRevision(revisionId) is not { } revision)
        {
            return RevisionNotFound();
        }

        var sealable = CheckSealable(revisionId, revision.Review.Revision);
        return sealable.IsSuccess ? Result.Ok() : sealable.ConvertError();
    }

    /// <summary>Records the approval of an authorized reviewer for the expected lane of the exact reviewed content.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="reviewed">The review version the reviewer saw.</param>
    /// <param name="lane">The lane the reviewer approves.</param>
    /// <param name="reasonCode">The host-defined review reason.</param>
    /// <param name="currentOrigin">The current source and template provenance read by the host.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure for an absent revision, stale content or provenance, or a lane out of order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the lane or reason code is blank or too long.</exception>
    public Result Approve(
        Guid revisionId, ReviewRevision reviewed, string lane, string reasonCode, DocumentOrigin currentOrigin, DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        RequireReason(reasonCode);
        return Apply(revisionId, context, DocumentLifecycleOperation.Approve, reasonCode, revision =>
            revision.Approve(reviewed, lane, context.ActorPseudonym, reasonCode, currentOrigin, context.OccurredAt));
    }

    /// <summary>
    /// Returns a revision in review, or an approved revision, for changes. Withdrawing an approval this way requires every
    /// lane to approve again after review restarts.
    /// </summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="reviewed">The review version the reviewer saw.</param>
    /// <param name="reasonCode">The host-defined review reason.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure for an absent revision, a stale review version, or another lifecycle state.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the reason code is blank or too long.</exception>
    public Result RequestChanges(Guid revisionId, ReviewRevision reviewed, string reasonCode, DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        RequireReason(reasonCode);
        return Apply(revisionId, context, DocumentLifecycleOperation.RequestChanges, reasonCode, revision =>
            revision.RequestChanges(reviewed, context.ActorPseudonym, reasonCode, context.OccurredAt));
    }

    /// <summary>
    /// Seals the approved revision with an artifact the host stored durably, supersedes older finalized revisions, advances
    /// the finalization history and clears a regeneration requirement.
    /// </summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="reviewed">The approved review version used to render the artifact.</param>
    /// <param name="artifact">The provenance of the stored artifact.</param>
    /// <param name="currentOrigin">The source and template provenance at finalization.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure when the revision is absent, not approved, stale, behind the finalization history, or marked for regeneration.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    public Result Seal(
        Guid revisionId, ReviewRevision reviewed, DocumentArtifact artifact, DocumentOrigin currentOrigin, DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        ArgumentNullException.ThrowIfNull(artifact);
        ArgumentNullException.ThrowIfNull(context);
        if (!artifact.IsComplete)
        {
            return Result.Invalid("The artifact provenance is incomplete.", "artifact",
                "Supply the handle, safe name, length, lowercase SHA-256, media type, renderer version and retention policy.");
        }

        var checkedRevision = CheckSealable(revisionId, reviewed);
        if (checkedRevision.IsFailure)
        {
            return checkedRevision.ConvertError();
        }

        var target = checkedRevision.Value;
        var freshness = target.CheckOrigin(currentOrigin);
        if (freshness.IsFailure)
        {
            return freshness;
        }

        target.Seal(artifact, context.OccurredAt);
        Record(target, DocumentLifecycleOperation.Finalize, context);
        foreach (var previous in revisions.Where(revision => revision.Number < target.Number && revision.IsFinalized))
        {
            previous.Supersede(context.OccurredAt);
            Record(previous, DocumentLifecycleOperation.Supersede, context);
        }

        HighestFinalizedRevision = target.Number;
        RegenerationRequiredRevisionId = null;
        return Result.Ok();
    }

    /// <summary>Withdraws a finalized revision from use with a host-defined reason, keeping its evidence and artifact provenance.</summary>
    /// <param name="revisionId">The revision identity.</param>
    /// <param name="reasonCode">The host-defined void reason.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <returns>A success, or a failure when the revision is absent or not finalized.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the reason code is blank or too long.</exception>
    public Result Void(Guid revisionId, string reasonCode, DocumentOperationContext context)
    {
        RequireReason(reasonCode);
        return Apply(revisionId, context, DocumentLifecycleOperation.Void, reasonCode, revision => revision.Void(reasonCode, context.OccurredAt));
    }

    /// <summary>
    /// Marks the lineage as requiring regeneration because the finalized artifact of a revision could not be reproduced,
    /// such as after a restore. That revision and every older one can no longer be finalized, the finalized revisions older
    /// than it are superseded, and finalizing a newer revision clears the mark.
    /// </summary>
    /// <remarks>
    /// A restore can also lack the revision itself. Such a revision was generated after every revision the lineage holds, so
    /// none of the held revisions can be finalized any more, and the audit entry carries the revision number zero.
    /// </remarks>
    /// <param name="revisionId">The revision whose artifact was lost, held by the lineage or not.</param>
    /// <param name="context">The actor, correlation and time of the operation.</param>
    /// <exception cref="ArgumentNullException">Thrown when the context is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the revision identity is empty.</exception>
    public void RequireRegeneration(Guid revisionId, DocumentOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (revisionId == Guid.Empty)
        {
            throw new ArgumentException("A revision identifier is required.", nameof(revisionId));
        }

        var lost = GetRevision(revisionId);
        foreach (var previous in revisions.Where(revision => revision.IsFinalized && (lost is null || revision.Number < lost.Number)))
        {
            previous.Supersede(context.OccurredAt);
            Record(previous, DocumentLifecycleOperation.Supersede, context);
        }

        RegenerationRequiredRevisionId = revisionId;
        HighestFinalizedRevision = Math.Max(HighestFinalizedRevision, lost?.Number ?? HighestRevision);
        Record(revisionId, lost?.Number ?? 0, DocumentLifecycleOperation.RequireRegeneration, context, null);
    }

    /// <summary>Checks that a revision can be sealed with an artifact rendered from the targeted approval.</summary>
    internal Result<DocumentRevision> CheckSealable(Guid revisionId, ReviewRevision reviewed)
    {
        var revision = GetRevision(revisionId);
        if (revision is null)
        {
            return RevisionNotFound<DocumentRevision>();
        }

        if (RequiresRegenerationOf(revision))
        {
            return Result.Conflict<DocumentRevision>("The document must be regenerated before it can be finalized.");
        }

        if (revision.Number <= HighestFinalizedRevision)
        {
            return Result.Conflict<DocumentRevision>("A newer revision of the document was already finalized.");
        }

        var approval = revision.CheckApproval(reviewed);
        return approval.IsFailure ? approval.ConvertError<DocumentRevision>() : Result.Ok(revision);
    }

    private static Result CheckGenerated(DocumentOrigin origin, DocumentContent content)
    {
        if (!origin.IsComplete)
        {
            return Result.Invalid("Document provenance is incomplete.", "origin", "A source, source version and template identity are required.");
        }

        return content.HasStaffOverrides
            ? Result.Invalid("Generated content cannot carry staff overrides.", "content", "Leave staff overrides to the review workflow.")
            : Result.Ok();
    }

    private static void RequireReason(string reasonCode)
    {
        ArgumentNullException.ThrowIfNull(reasonCode);
        if (!DocumentIdentifier.IsBounded(reasonCode))
        {
            throw new ArgumentException("A bounded reason code is required.", nameof(reasonCode));
        }
    }

    private static Result<T> RevisionNotFound<T>()
        where T : notnull => Result.NotFound<T>("The document revision does not exist in this lineage.");

    private static Result RevisionNotFound() => Result.NotFound("The document revision does not exist in this lineage.");

    private static Result<DocumentLineage> InvalidSnapshot() =>
        Result.Invalid<DocumentLineage>("Stored document state is inconsistent.", "snapshot",
            "The stored content, review evidence, lifecycle state and finalization history must agree.");

    private Result Apply(
        Guid revisionId, DocumentOperationContext context, DocumentLifecycleOperation operation, string? reasonCode,
        Func<DocumentRevision, Result> change)
    {
        ArgumentNullException.ThrowIfNull(context);
        var revision = GetRevision(revisionId);
        if (revision is null)
        {
            return RevisionNotFound();
        }

        var result = change(revision);
        if (result.IsSuccess)
        {
            Record(revision, operation, context, reasonCode);
        }

        return result;
    }

    private void Record(
        DocumentRevision revision, DocumentLifecycleOperation operation, DocumentOperationContext context, string? reasonCode = null) =>
        Record(revision.Id, revision.Number, operation, context, reasonCode);

    private void Record(
        Guid revisionId, int revisionNumber, DocumentLifecycleOperation operation, DocumentOperationContext context, string? reasonCode) =>
        pendingAuditEntries.Add(new DocumentLifecycleAuditEntry(
            Id, revisionId, revisionNumber, operation, context.ActorPseudonym, context.CorrelationId, reasonCode,
            context.OccurredAt.UtcDateTime));
}
