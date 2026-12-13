using static SharedKernel.DocumentWorkflow.Tests.Unit.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Exercises the lifecycle rules a lineage enforces across its revisions.</summary>
public sealed class DocumentLineageLifecycleTests
{
    [Fact]
    public async Task Regeneration_keeps_the_finalized_revision_current_until_the_new_revision_is_finalized()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        consumer.BuildNumber = "20";
        consumer.SourceVersion = "build-2";

        // Act
        var regenerated = await Generator(consumer).Regenerate(lineage, first.Id, Context(minutes: 2), ct);
        var second = regenerated.ShouldBeSuccess();
        var statusBeforeFinalization = first.Status;
        ApproveAndSeal(lineage, second, "private/release-2", minutes: 3);

        // Assert
        statusBeforeFinalization.ShouldBe(DocumentLifecycleStatus.Finalized);
        first.Status.ShouldBe(DocumentLifecycleStatus.Superseded);
        first.Artifact.ShouldNotBeNull().Reference.ShouldBe("private/release-1");
        second.Status.ShouldBe(DocumentLifecycleStatus.Finalized);
        second.ReplacesRevisionId.ShouldBe(first.Id);
        lineage.HighestFinalizedRevision.ShouldBe(2);
    }

    [Fact]
    public async Task A_voided_revision_can_be_regenerated_once_and_a_replaced_revision_cannot()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        lineage.Void(first.Id, "approval-withdrawn", Context(minutes: 2)).ShouldBeSuccess();
        var generator = Generator(consumer);

        // Act
        var regenerated = await generator.Regenerate(lineage, first.Id, Context(minutes: 3), ct);
        var again = await generator.Regenerate(lineage, first.Id, Context(minutes: 4), ct);
        var missing = await generator.Regenerate(lineage, Guid.CreateVersion7(), Context(minutes: 4), ct);

        // Assert
        var second = regenerated.ShouldBeSuccess();
        second.Number.ShouldBe(2);
        second.ReplacesRevisionId.ShouldBe(first.Id);
        first.Status.ShouldBe(DocumentLifecycleStatus.Voided);
        again.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        missing.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        lineage.CanRegenerate(first.Id).ShouldBeFalse();
        lineage.CanRegenerate(second.Id).ShouldBeTrue();
    }

    [Fact]
    public async Task Only_a_finalized_revision_can_be_voided_and_the_reason_is_kept()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];

        // Act
        var draftVoid = lineage.Void(revision.Id, "administrative", Context());
        Approve(lineage, revision);
        var approvedVoid = lineage.Void(revision.Id, "administrative", Context());
        lineage.Seal(revision.Id, revision.Review.Revision, Artifact("private/release-1", [1]), revision.Origin, Context(minutes: 2))
            .ShouldBeSuccess();
        Action blankReason = () => _ = lineage.Void(revision.Id, " ", Context(minutes: 3));
        var finalizedVoid = lineage.Void(revision.Id, "administrative", Context(minutes: 3));

        // Assert
        draftVoid.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        approvedVoid.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        blankReason.ShouldThrow<ArgumentException>();
        finalizedVoid.ShouldBeSuccess();
        revision.Status.ShouldBe(DocumentLifecycleStatus.Voided);
        revision.VoidReason.ShouldBe("administrative");
        revision.Artifact.ShouldNotBeNull();
        lineage.Void(revision.Id, "administrative", Context(minutes: 4)).ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
    }

    [Fact]
    public async Task Finalization_history_only_advances_and_revisions_are_found_by_identity()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = lineage.Revisions[0];
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 1))
            .ShouldBeSuccess();
        ApproveAndSeal(lineage, second, "private/release-2", minutes: 2);
        Approve(lineage, first, minutes: 3);

        // Act
        var older = lineage.Seal(first.Id, first.Review.Revision, Artifact("private/release-1", [1]), first.Origin, Context(minutes: 4));
        var missing = lineage.BeginReview(Guid.CreateVersion7(), Context(minutes: 4));

        // Assert
        older.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        missing.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        first.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        lineage.HighestFinalizedRevision.ShouldBe(2);
        lineage.HighestRevision.ShouldBe(2);
        lineage.GetRevision(second.Id).ShouldBeSameAs(second);
        lineage.GetRevision(Guid.CreateVersion7()).ShouldBeNull();
    }

    [Fact]
    public async Task A_regeneration_requirement_blocks_older_revisions_until_a_newer_revision_is_finalized()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 2))
            .ShouldBeSuccess();
        Approve(lineage, second, minutes: 3);

        // Act
        lineage.RequireRegeneration(second.Id, Context(minutes: 4));
        var sealable = lineage.CheckSealable(second.Id);
        var blocked = lineage.Seal(second.Id, second.Review.Revision, Artifact("private/release-2", [2]), second.Origin, Context(minutes: 5));
        var third = lineage.Regenerate(second.Id, second.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 6))
            .ShouldBeSuccess();
        var thirdBlocked = lineage.RequiresRegenerationOf(third);
        ApproveAndSeal(lineage, third, "private/release-3", minutes: 7);

        // Assert
        sealable.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        first.Status.ShouldBe(DocumentLifecycleStatus.Superseded);
        blocked.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        thirdBlocked.ShouldBeFalse();
        lineage.RequiresRegeneration.ShouldBeFalse();
        lineage.HighestFinalizedRevision.ShouldBe(3);
    }

    [Fact]
    public async Task A_lost_revision_the_lineage_does_not_hold_blocks_every_held_revision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 2))
            .ShouldBeSuccess();
        Approve(lineage, second, minutes: 3);
        lineage.ClearPendingAuditEntries();
        var lost = Guid.CreateVersion7();

        // Act
        lineage.RequireRegeneration(lost, Context(minutes: 4));

        // Assert
        lineage.RegenerationRequiredRevisionId.ShouldBe(lost);
        lineage.HighestFinalizedRevision.ShouldBe(2);
        first.Status.ShouldBe(DocumentLifecycleStatus.Superseded);
        lineage.RequiresRegenerationOf(second).ShouldBeTrue();
        lineage.CheckSealable(second.Id).ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        lineage.PendingAuditEntries.Select(entry => (entry.Operation, entry.RevisionId, entry.RevisionNumber)).ShouldBe(
        [
            (DocumentLifecycleOperation.Supersede, first.Id, 1),
            (DocumentLifecycleOperation.RequireRegeneration, lost, 0),
        ]);
        DocumentLineage.Restore(lineage.Snapshot()).ShouldBeSuccess().RegenerationRequiredRevisionId.ShouldBe(lost);
    }

    [Fact]
    public async Task State_checks_tell_a_host_whether_to_read_the_sources_of_a_decision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];

        // Act
        var draft = (lineage.CheckApprovable(revision.Id), lineage.CheckSealable(revision.Id));
        lineage.BeginReview(revision.Id, Context(minutes: 1)).ShouldBeSuccess();
        var inReview = (lineage.CheckApprovable(revision.Id), lineage.CheckSealable(revision.Id));
        lineage.Approve(
            revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked", revision.Origin, Context(minutes: 2)).ShouldBeSuccess();
        var approved = (lineage.CheckApprovable(revision.Id), lineage.CheckSealable(revision.Id));
        var absent = (lineage.CheckApprovable(Guid.CreateVersion7()), lineage.CheckSealable(Guid.CreateVersion7()));

        // Assert
        draft.Item1.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        draft.Item2.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        inReview.Item1.ShouldBeSuccess();
        inReview.Item2.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        approved.Item1.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        approved.Item2.ShouldBeSuccess();
        absent.Item1.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        absent.Item2.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
    }

    [Fact]
    public async Task Staff_overrides_keep_the_generated_value_and_carry_forward_while_it_is_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = lineage.Revisions[0];
        lineage.EditField(first.Id, "summary", "Reviewed by staff", Context()).ShouldBeSuccess();
        var generator = Generator(consumer);

        // Act
        var unchangedResult = await generator.Regenerate(lineage, first.Id, Context(minutes: 1), ct);
        var unchanged = unchangedResult.ShouldBeSuccess();
        consumer.Summary = "Ready for release";
        var changedResult = await generator.Regenerate(lineage, unchanged.Id, Context(minutes: 2), ct);
        var changed = changedResult.ShouldBeSuccess();

        // Assert
        var edited = first.Content.FindField("summary").ShouldNotBeNull();
        edited.Value.ShouldBe("Ready for review");
        edited.StaffOverride.ShouldBe("Reviewed by staff");
        edited.RenderedValue.ShouldBe("Reviewed by staff");
        unchanged.Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBe("Reviewed by staff");
        changed.Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBeNull();
        changed.Content.FindField("summary").ShouldNotBeNull().RenderedValue.ShouldBe("Ready for release");
    }

    [Fact]
    public async Task Every_section_renders_in_order_with_staff_overrides()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];
        lineage.EditField(revision.Id, "summary", "Reviewed by staff", Context()).ShouldBeSuccess();

        // Act
        var request = revision.Content.ToRenderRequest();

        // Assert
        request.Title.ShouldBe("Release note");
        request.Branding.ShouldNotBeNull().BrandName.ShouldBe("Release office");
        request.Sections.Select(section => section.Heading).ShouldBe(["Build results", "Terms", "Terms evidence"]);
        request.Sections[0].Fields.Select(field => field.Value).ShouldBe(["19", "Reviewed by staff"]);
        request.Sections[1].Fields.ShouldHaveSingleItem().Value.ShouldBe("Supported for twelve months.");
        request.Sections[2].Fields.ShouldHaveSingleItem().Value.ShouldBe("release-note version 1");
    }

    [Fact]
    public async Task Every_transition_records_a_metadata_audit_entry_with_its_revision_and_correlation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = lineage.Revisions[0];

        // Act
        lineage.BeginReview(first.Id, Context(minutes: 1)).ShouldBeSuccess();
        lineage.EditField(first.Id, "summary", "Reviewed", Context(minutes: 2)).ShouldBeSuccess();
        lineage.EditField(first.Id, "summary", "Reviewed", Context(minutes: 3)).ShouldBeSuccess();
        lineage.Approve(first.Id, first.Review.Revision, DocumentReviewLanes.Approval, "checked", first.Origin, Context(minutes: 4))
            .ShouldBeSuccess();
        lineage.RequestChanges(first.Id, first.Review.Revision, "revise", Context(minutes: 5)).ShouldBeSuccess();
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 6))
            .ShouldBeSuccess();
        ApproveAndSeal(lineage, second, "private/release-2", minutes: 7);
        lineage.Void(second.Id, "administrative", Context(minutes: 8)).ShouldBeSuccess();

        // Assert
        lineage.PendingAuditEntries.Select(entry => entry.Operation).ShouldBe(
        [
            DocumentLifecycleOperation.Generate, DocumentLifecycleOperation.BeginReview, DocumentLifecycleOperation.EditField,
            DocumentLifecycleOperation.Approve, DocumentLifecycleOperation.RequestChanges, DocumentLifecycleOperation.Regenerate,
            DocumentLifecycleOperation.BeginReview, DocumentLifecycleOperation.Approve, DocumentLifecycleOperation.Finalize,
            DocumentLifecycleOperation.Void,
        ]);
        lineage.PendingAuditEntries.Select(entry => entry.CorrelationId).ShouldBe(
            ["request-0", "request-1", "request-2", "request-4", "request-5", "request-6", "request-7", "request-7", "request-7", "request-8"]);
        lineage.PendingAuditEntries.Take(5).ShouldAllSatisfy(entry => entry.RevisionId.ShouldBe(first.Id));
        lineage.PendingAuditEntries.Skip(5).ShouldAllSatisfy(entry => entry.RevisionId.ShouldBe(second.Id));
        lineage.PendingAuditEntries.ShouldAllSatisfy(entry => entry.LineageId.ShouldBe(lineage.Id));
        lineage.PendingAuditEntries.ShouldAllSatisfy(entry => entry.ActorPseudonym.ShouldBe("staff-1"));
        lineage.PendingAuditEntries.Select(entry => entry.RevisionNumber).ShouldBe([1, 1, 1, 1, 1, 2, 2, 2, 2, 2]);
        lineage.PendingAuditEntries[^1].ReasonCode.ShouldBe("administrative");
        lineage.PendingAuditEntries[^1].OccurredAtUtc.ShouldBe(Now.AddMinutes(8).UtcDateTime);
        lineage.PendingAuditEntries[^1].ToString().ShouldNotContain("administrative", StringComparison.Ordinal);
        lineage.ClearPendingAuditEntries();
        lineage.PendingAuditEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Finalizing_records_the_superseded_revision_in_the_same_correlation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 2))
            .ShouldBeSuccess();
        lineage.ClearPendingAuditEntries();

        // Act
        ApproveAndSeal(lineage, second, "private/release-2", minutes: 3);

        // Assert
        lineage.PendingAuditEntries.Select(entry => (entry.Operation, entry.RevisionId)).ShouldBe(
        [
            (DocumentLifecycleOperation.BeginReview, second.Id), (DocumentLifecycleOperation.Approve, second.Id),
            (DocumentLifecycleOperation.Finalize, second.Id), (DocumentLifecycleOperation.Supersede, first.Id),
        ]);
    }

    [Fact]
    public async Task A_single_reviewer_can_return_an_approved_revision_for_changes_and_approve_it_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);
        var approvedVersion = revision.Review.Revision;

        // Act
        var returned = lineage.RequestChanges(revision.Id, approvedVersion, "withdrawn", Context(minutes: 2));
        var statusAfterReturn = revision.Status;
        var staleApproval = lineage.Approve(revision.Id, approvedVersion, DocumentReviewLanes.Approval, "checked", revision.Origin,
            Context(minutes: 3));
        lineage.BeginReview(revision.Id, Context(minutes: 3)).ShouldBeSuccess();
        var approvedAgain = lineage.Approve(revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked",
            revision.Origin, Context(minutes: 4));

        // Assert
        returned.ShouldBeSuccess();
        statusAfterReturn.ShouldBe(DocumentLifecycleStatus.ChangesRequested);
        staleApproval.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        approvedAgain.ShouldBeSuccess();
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        revision.Review.Revision.ContentHash.ShouldBe(approvedVersion.ContentHash);
        revision.Review.Revision.Number.ShouldBeGreaterThan(approvedVersion.Number);
        revision.Review.Entries.Select(entry => entry.Decision)
            .ShouldBe([ReviewDecision.Approved, ReviewDecision.ChangesRequested, ReviewDecision.Approved]);
        revision.Review.Entries.ShouldAllSatisfy(entry => entry.ActorPseudonym.ShouldBe("staff-1"));
    }

    [Fact]
    public async Task Edits_revoke_approval_while_read_only_fields_stale_reviews_and_stale_provenance_are_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct, ["technical", "release"]);
        var revision = lineage.Revisions[0];
        lineage.BeginReview(revision.Id, Context()).ShouldBeSuccess();
        lineage.Approve(revision.Id, revision.Review.Revision, "technical", "checked", revision.Origin, Context()).ShouldBeSuccess();
        var partial = revision.Status;
        lineage.Approve(revision.Id, revision.Review.Revision, "release", "checked", revision.Origin, Context()).ShouldBeSuccess();
        var approved = revision.Review.Revision;

        // Act
        var locked = lineage.EditField(revision.Id, "build-number", "20", Context(minutes: 1));
        var unknown = lineage.EditField(revision.Id, "absent", "20", Context(minutes: 1));
        var edited = lineage.EditField(revision.Id, "summary", "Edited after approval", Context(minutes: 1));
        var staleReview = lineage.Approve(revision.Id, approved, "technical", "checked", revision.Origin, Context(minutes: 2));
        var staleSource = lineage.Approve(revision.Id, revision.Review.Revision, "technical", "checked",
            revision.Origin with { SourceVersion = "build-2" }, Context(minutes: 2));
        var staleTemplate = lineage.Approve(revision.Id, revision.Review.Revision, "technical", "checked",
            revision.Origin with { TemplateVersion = "2" }, Context(minutes: 2));
        var unapproved = lineage.Seal(revision.Id, revision.Review.Revision, Artifact("private/release-1", [1]), revision.Origin,
            Context(minutes: 3));

        // Assert
        partial.ShouldBe(DocumentLifecycleStatus.InReview);
        locked.ShouldBeFailure(ResultStatus.Forbidden, ResultErrorCodes.Forbidden);
        unknown.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        edited.ShouldBeSuccess();
        revision.Status.ShouldBe(DocumentLifecycleStatus.InReview);
        revision.Review.IsApproved.ShouldBeFalse();
        revision.Review.Revision.ContentHash.ShouldNotBe(approved.ContentHash);
        staleReview.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        staleSource.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        staleTemplate.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        unapproved.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
    }

    [Fact]
    public async Task A_finalized_revision_is_immutable()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");

        // Act
        var edit = lineage.EditField(revision.Id, "summary", "late edit", Context(minutes: 2));
        var review = lineage.BeginReview(revision.Id, Context(minutes: 2));
        var changes = lineage.RequestChanges(revision.Id, revision.Review.Revision, "late", Context(minutes: 2));

        // Assert
        edit.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        review.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        changes.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        revision.FinalizedAt.ShouldBe(Now.AddMinutes(1));
        revision.RetentionExpiresAt.ShouldBeNull();
    }

    [Fact]
    public async Task Generation_rejects_overrides_incomplete_provenance_and_another_source()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];
        var content = consumer.Create("19");
        var overridden = new DocumentContent("en", "Release note",
            [new DocumentContentSection("Build", [new DocumentContentField("summary", "Summary", "x", DocumentPrivacyClassification.Public, true)
            {
                StaffOverride = "y",
            }])], null);

        // Act
        var withOverride = DocumentLineage.Create(Guid.CreateVersion7(), revision.Origin, overridden, DocumentReviewLanes.SingleReviewer,
            DraftRetention, Context());
        var incomplete = DocumentLineage.Create(Guid.CreateVersion7(), revision.Origin with { TemplateId = " " }, content,
            DocumentReviewLanes.SingleReviewer, DraftRetention, Context());
        var emptyIdentity = DocumentLineage.Create(Guid.Empty, revision.Origin, content, DocumentReviewLanes.SingleReviewer, DraftRetention,
            Context());
        var otherSource = lineage.Regenerate(revision.Id, revision.Origin with { SourceId = Guid.CreateVersion7() }, content,
            DraftRetention, Context());

        // Assert
        withOverride.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        incomplete.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        emptyIdentity.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        otherSource.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        lineage.Revisions.ShouldHaveSingleItem();
        revision.RetentionExpiresAt.ShouldBe(Now + DraftRetention);
        revision.IsExpiredDraft(Now + DraftRetention).ShouldBeTrue();
        revision.IsExpiredDraft(Now).ShouldBeFalse();
    }
}
