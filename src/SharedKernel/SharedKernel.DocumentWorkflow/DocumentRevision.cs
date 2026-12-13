using SharedKernel.Results;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Tracks the lifecycle, review evidence, and artifact provenance of one revision in a document lineage.</summary>
/// <remarks>Change a revision through its <see cref="DocumentLineage"/>, which enforces the rules across revisions.</remarks>
public sealed class DocumentRevision
{
    private DocumentRevision(
        Guid id,
        Guid lineageId,
        int number,
        Guid? replacesRevisionId,
        DocumentOrigin origin,
        DocumentContent content,
        ReviewHistory review)
    {
        Id = id;
        LineageId = lineageId;
        Number = number;
        ReplacesRevisionId = replacesRevisionId;
        Origin = origin;
        Content = content;
        Review = review;
    }

    /// <summary>Gets the revision identity.</summary>
    public Guid Id { get; }

    /// <summary>Gets the identity shared by all revisions of the document.</summary>
    public Guid LineageId { get; }

    /// <summary>Gets the revision number within the lineage.</summary>
    public int Number { get; }

    /// <summary>Gets the revision this one replaced, or null for the first revision of the lineage.</summary>
    public Guid? ReplacesRevisionId { get; }

    /// <summary>Gets the source and template provenance captured at generation.</summary>
    public DocumentOrigin Origin { get; }

    /// <summary>Gets the structured content, including staff overrides.</summary>
    public DocumentContent Content { get; private set; }

    /// <summary>Gets the ordered review evidence and current content fingerprint.</summary>
    public ReviewHistory Review { get; private set; }

    /// <summary>Gets the lifecycle phase.</summary>
    public DocumentLifecycleStatus Status { get; private set; } = DocumentLifecycleStatus.DraftGenerated;

    /// <summary>Gets when the revision was generated.</summary>
    public DateTimeOffset CreatedAt { get; private init; }

    /// <summary>Gets when the revision last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Gets when the unfinalized revision becomes eligible for purge, or null once it is finalized.</summary>
    public DateTimeOffset? RetentionExpiresAt { get; private set; }

    /// <summary>Gets when the revision was finalized, or null.</summary>
    public DateTimeOffset? FinalizedAt { get; private set; }

    /// <summary>Gets the provenance of the finalized artifact, kept after the revision is superseded or voided.</summary>
    public DocumentArtifact? Artifact { get; private set; }

    /// <summary>Gets the host-defined reason recorded when the revision was voided, or null.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>Gets whether this revision is the finalized, current artifact of its lineage.</summary>
    public bool IsFinalized => Status == DocumentLifecycleStatus.Finalized;

    /// <summary>Gets whether this revision was superseded or voided and can no longer be issued.</summary>
    public bool IsRetired => Status is DocumentLifecycleStatus.Superseded or DocumentLifecycleStatus.Voided;

    /// <summary>Returns whether this unfinalized revision is past its retention period.</summary>
    /// <param name="now">The time of the check.</param>
    /// <returns><see langword="true"/> when the revision was never finalized and its retention expired at or before <paramref name="now"/>.</returns>
    public bool IsExpiredDraft(DateTimeOffset now) => FinalizedAt is null && RetentionExpiresAt <= now;

    /// <summary>Checks that the source and template still match the provenance captured at generation.</summary>
    /// <param name="currentOrigin">The current source and template provenance read by the host, or null when the source is gone.</param>
    /// <returns>A success, or a conflict that names whether the source or the template changed.</returns>
    public Result CheckOrigin(DocumentOrigin? currentOrigin)
    {
        if (currentOrigin is null || currentOrigin.SourceId != Origin.SourceId ||
            !string.Equals(currentOrigin.SourceVersion, Origin.SourceVersion, StringComparison.Ordinal))
        {
            return Result.Conflict("The document source changed after generation. Regenerate the draft and review it again.");
        }

        return string.Equals(currentOrigin.TemplateId, Origin.TemplateId, StringComparison.Ordinal) &&
            string.Equals(currentOrigin.TemplateVersion, Origin.TemplateVersion, StringComparison.Ordinal)
            ? Result.Ok()
            : Result.Conflict("The document template changed after generation. Regenerate the draft and review it again.");
    }

    /// <summary>Captures the revision for durable storage.</summary>
    /// <returns>The typed snapshot.</returns>
    public DocumentRevisionSnapshot Snapshot() => new(
        Id, LineageId, Number, ReplacesRevisionId, Origin, Content, Review.Snapshot(), Status, CreatedAt, UpdatedAt,
        RetentionExpiresAt, FinalizedAt, Artifact, VoidReason);

    /// <summary>Returns a diagnostic representation without document content or storage handles.</summary>
    /// <returns>The redacted representation.</returns>
    public override string ToString() => $"{nameof(DocumentRevision)} [redacted]";

    /// <summary>Creates the first generated draft of a lineage with its own empty review.</summary>
    internal static DocumentRevision Create(
        Guid lineageId, DocumentOrigin origin, DocumentContent content, IEnumerable<string> lanes, DateTimeOffset createdAt,
        DateTimeOffset retentionExpiresAt)
    {
        const int number = 1;
        var id = Guid.CreateVersion7(createdAt);
        return new DocumentRevision(
            id, lineageId, number, null, origin, content, StartReview(lineageId, id, number, origin, content, lanes))
        {
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            RetentionExpiresAt = retentionExpiresAt,
        };
    }

    /// <summary>Creates the draft that replaces this revision, carrying its staff overrides and review lanes.</summary>
    internal DocumentRevision Regenerate(
        int number, DocumentOrigin origin, DocumentContent content, DateTimeOffset createdAt, DateTimeOffset retentionExpiresAt)
    {
        var id = Guid.CreateVersion7(createdAt);
        var carried = content.CarryStaffOverrides(Content);
        return new DocumentRevision(
            id, LineageId, number, Id, origin, carried, StartReview(LineageId, id, number, origin, carried, Review.Lanes))
        {
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            RetentionExpiresAt = retentionExpiresAt,
        };
    }

    /// <summary>Reconstructs a revision after validating its complete stored snapshot, or returns null for inconsistent state.</summary>
    internal static DocumentRevision? Restore(DocumentRevisionSnapshot? snapshot)
    {
        if (snapshot is null || snapshot.Id == Guid.Empty || snapshot.LineageId == Guid.Empty || snapshot.Number <= 0 ||
            snapshot.ReplacesRevisionId == Guid.Empty || snapshot.ReplacesRevisionId == snapshot.Id ||
            snapshot.Origin is not { IsComplete: true } || snapshot.Content is null || snapshot.UpdatedAt < snapshot.CreatedAt ||
            !HasConsistentRecords(snapshot))
        {
            return null;
        }

        var restored = ReviewHistory.Restore(snapshot.Review);
        if (restored.IsFailure)
        {
            return null;
        }

        var review = restored.Value;
        var digest = snapshot.Content.CalculateHash(snapshot.LineageId, snapshot.Id, snapshot.Number, snapshot.Origin);
        if (!string.Equals(digest, review.Revision.ContentHash, StringComparison.Ordinal) || !HasConsistentReview(snapshot.Status, review))
        {
            return null;
        }

        return new DocumentRevision(
            snapshot.Id, snapshot.LineageId, snapshot.Number, snapshot.ReplacesRevisionId, snapshot.Origin, snapshot.Content, review)
        {
            Status = snapshot.Status,
            CreatedAt = snapshot.CreatedAt,
            UpdatedAt = snapshot.UpdatedAt,
            RetentionExpiresAt = snapshot.RetentionExpiresAt,
            FinalizedAt = snapshot.FinalizedAt,
            Artifact = snapshot.Artifact,
            VoidReason = snapshot.VoidReason,
        };
    }

    /// <summary>Starts human review of a generated or returned draft.</summary>
    internal Result BeginReview(DateTimeOffset at)
    {
        switch (Status)
        {
            case DocumentLifecycleStatus.DraftGenerated:
                Change(DocumentLifecycleStatus.InReview, at);
                return Result.Ok();
            case DocumentLifecycleStatus.ChangesRequested:
                ResetReview(Content, DocumentLifecycleStatus.InReview, at);
                return Result.Ok();
            default:
                return Result.Conflict("This revision cannot enter human review.");
        }
    }

    /// <summary>
    /// Sets the staff override of an editable field and invalidates approvals. Returns false, without a change, when the
    /// field already renders the value.
    /// </summary>
    internal Result<bool> EditField(string fieldId, string value, DateTimeOffset at)
    {
        if (Status is DocumentLifecycleStatus.Finalized or DocumentLifecycleStatus.Superseded or DocumentLifecycleStatus.Voided)
        {
            return Result.Conflict<bool>("This revision is immutable.");
        }

        var field = Content.FindField(fieldId);
        if (field is null)
        {
            return Result.NotFound<bool>("The document field does not exist.");
        }

        if (!field.IsEditable)
        {
            return Result.Forbidden<bool>("The document field is read-only.");
        }

        if (string.Equals(field.RenderedValue, value, StringComparison.Ordinal))
        {
            return Result.Ok(false);
        }

        var phase = Status == DocumentLifecycleStatus.DraftGenerated ? Status : DocumentLifecycleStatus.InReview;
        ResetReview(Content.WithStaffOverride(fieldId, value), phase, at);
        return Result.Ok(true);
    }

    /// <summary>Records an approval for the expected lane after checking that the provenance is still current.</summary>
    internal Result Approve(
        ReviewRevision reviewed, string lane, string actorPseudonym, string reasonCode, DocumentOrigin? currentOrigin, DateTimeOffset at)
    {
        var open = CheckInReview();
        if (open.IsFailure)
        {
            return open;
        }

        var freshness = CheckOrigin(currentOrigin);
        if (freshness.IsFailure)
        {
            return freshness;
        }

        var recorded = Review.RecordHumanDecision(reviewed, lane, ReviewDecision.Approved, actorPseudonym, at, reasonCode);
        if (recorded.IsFailure)
        {
            return recorded.ConvertError();
        }

        Review = recorded.Value;
        Change(Review.IsApproved ? DocumentLifecycleStatus.Approved : DocumentLifecycleStatus.InReview, at);
        return Result.Ok();
    }

    /// <summary>
    /// Returns an in-review or approved revision for changes. An approved revision starts a new review revision of the same
    /// content first, so the request is recorded in the first lane and every lane must approve again.
    /// </summary>
    internal Result RequestChanges(ReviewRevision reviewed, string actorPseudonym, string reasonCode, DateTimeOffset at)
    {
        if (Status is not (DocumentLifecycleStatus.InReview or DocumentLifecycleStatus.Approved))
        {
            return Result.Conflict("Only a revision in review or approved can be returned for changes.");
        }

        if (reviewed != Review.Revision)
        {
            return Result.Conflict("The request for changes targets a stale review revision.");
        }

        var history = Status == DocumentLifecycleStatus.Approved ? RestartReview(Review.Revision.ContentHash) : Review;
        Review = history.RecordHumanDecision(
            history.Revision, history.ExpectedHumanLane!, ReviewDecision.ChangesRequested, actorPseudonym, at, reasonCode).Value;
        Change(DocumentLifecycleStatus.ChangesRequested, at);
        return Result.Ok();
    }

    /// <summary>Checks that human review is open.</summary>
    internal Result CheckInReview() =>
        Status == DocumentLifecycleStatus.InReview ? Result.Ok() : Result.Conflict("Approval requires active human review.");

    /// <summary>Checks that the targeted review version is the approved one.</summary>
    internal Result CheckApproval(ReviewRevision reviewed) =>
        Status == DocumentLifecycleStatus.Approved && reviewed == Review.Revision
            ? Result.Ok()
            : Result.Conflict("Finalization requires an artifact rendered from the approved review version.");

    /// <summary>Seals the approved revision with its artifact provenance; the lineage has checked approval and freshness.</summary>
    internal void Seal(DocumentArtifact artifact, DateTimeOffset at)
    {
        Artifact = artifact;
        FinalizedAt = at;
        RetentionExpiresAt = null;
        Change(DocumentLifecycleStatus.Finalized, at);
    }

    /// <summary>Marks a finalized revision as replaced by a newer finalized revision.</summary>
    internal void Supersede(DateTimeOffset at) => Change(DocumentLifecycleStatus.Superseded, at);

    /// <summary>Withdraws a finalized revision from use while keeping its evidence and artifact provenance.</summary>
    internal Result Void(string reasonCode, DateTimeOffset at)
    {
        if (Status != DocumentLifecycleStatus.Finalized)
        {
            return Result.Conflict("Only a finalized revision can be voided.");
        }

        VoidReason = reasonCode;
        Change(DocumentLifecycleStatus.Voided, at);
        return Result.Ok();
    }

    private void Change(DocumentLifecycleStatus status, DateTimeOffset at)
    {
        Status = status;
        UpdatedAt = at;
    }

    private void ResetReview(DocumentContent content, DocumentLifecycleStatus status, DateTimeOffset at)
    {
        Review = RestartReview(content.CalculateHash(LineageId, Id, Number, Origin));
        Content = content;
        Change(status, at);
    }

    /// <summary>Starts the next review revision; its number always advances, so the review history accepts it.</summary>
    private ReviewHistory RestartReview(string contentHash) =>
        Review.StartRevision(new ReviewRevision(checked(Review.Revision.Number + 1), contentHash)).Value;

    private static ReviewHistory StartReview(
        Guid lineageId, Guid id, int number, DocumentOrigin origin, DocumentContent content, IEnumerable<string> lanes) =>
        ReviewHistory.Start(new ReviewRevision(1, content.CalculateHash(lineageId, id, number, origin)), lanes);

    private static bool HasConsistentRecords(DocumentRevisionSnapshot snapshot)
    {
        var finalized = snapshot.Artifact is not null;
        var sealedStatus = snapshot.Status is DocumentLifecycleStatus.Finalized or DocumentLifecycleStatus.Superseded
            or DocumentLifecycleStatus.Voided;
        return finalized == sealedStatus &&
            (snapshot.FinalizedAt is not null) == finalized &&
            (snapshot.RetentionExpiresAt is null) == finalized &&
            (!finalized || snapshot.Artifact!.IsComplete) &&
            (snapshot.Status == DocumentLifecycleStatus.Voided) == (snapshot.VoidReason is not null) &&
            (snapshot.VoidReason is null || DocumentIdentifier.IsBounded(snapshot.VoidReason));
    }

    private static bool HasConsistentReview(DocumentLifecycleStatus status, ReviewHistory review) => status switch
    {
        DocumentLifecycleStatus.DraftGenerated => review.Entries.IsEmpty,
        DocumentLifecycleStatus.InReview => !review.IsApproved && !review.ChangesRequested,
        DocumentLifecycleStatus.ChangesRequested => review.ChangesRequested,
        DocumentLifecycleStatus.Approved or DocumentLifecycleStatus.Finalized or DocumentLifecycleStatus.Superseded
            or DocumentLifecycleStatus.Voided => review.IsApproved,
        _ => false,
    };
}
