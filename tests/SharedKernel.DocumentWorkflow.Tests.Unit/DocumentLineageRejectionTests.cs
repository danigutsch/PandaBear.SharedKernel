using static SharedKernel.DocumentWorkflow.Tests.Unit.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Verifies that a rejected operation leaves the lineage and its audit trail unchanged.</summary>
public sealed class DocumentLineageRejectionTests
{
    [Fact]
    public async Task Operations_on_a_missing_revision_change_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];
        var missing = Guid.CreateVersion7();
        lineage.ClearPendingAuditEntries();

        // Act
        var regenerated = lineage.Regenerate(missing, revision.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 1));
        var edited = lineage.EditField(missing, "summary", "Edited", Context(minutes: 1));
        var voided = lineage.Void(missing, "administrative", Context(minutes: 1));
        var finalized = lineage.Seal(missing, revision.Review.Revision, Artifact("private/release-1", [1]), revision.Origin, Context(minutes: 1));

        // Assert
        regenerated.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        edited.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        voided.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        finalized.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        lineage.CanRegenerate(missing).ShouldBeFalse();
        lineage.Revisions.ShouldHaveSingleItem().ShouldBeSameAs(revision);
        lineage.HighestRevision.ShouldBe(1);
        lineage.PendingAuditEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Regeneration_rejects_overridden_content_and_allocates_no_revision_number()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];
        lineage.EditField(revision.Id, "summary", "Edited", Context(minutes: 1)).ShouldBeSuccess();

        // Act
        var regenerated = lineage.Regenerate(revision.Id, revision.Origin, revision.Content, DraftRetention, Context(minutes: 2));

        // Assert
        regenerated.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        lineage.HighestRevision.ShouldBe(1);
        lineage.CanRegenerate(revision.Id).ShouldBeTrue();
    }

    [Fact]
    public async Task A_revision_is_replaced_at_most_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];
        var replacement = lineage.Regenerate(revision.Id, revision.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 1))
            .ShouldBeSuccess();

        // Act
        var repeated = lineage.Regenerate(revision.Id, revision.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 2));

        // Assert
        repeated.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        lineage.Revisions.Select(stored => stored.Id).ShouldBe([revision.Id, replacement.Id]);
        lineage.HighestRevision.ShouldBe(2);
    }

    [Fact]
    public async Task An_unavailable_source_leaves_the_lineage_without_a_new_revision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        consumer.SourceUnavailable = true;

        // Act
        var regenerated = await Generator(consumer).Regenerate(lineage, lineage.Revisions[0].Id, Context(minutes: 1), ct);
        Func<Task> withoutSource = async () => await Generator(consumer).ReadCurrentOrigin(Guid.Empty, ct).AsTask();

        // Assert
        await withoutSource.ShouldThrow<ArgumentException>();
        regenerated.ShouldBeFailure(ResultStatus.Unavailable, ResultErrorCodes.Unavailable);
        lineage.Revisions.ShouldHaveSingleItem();
        lineage.HighestRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Approval_is_refused_for_every_kind_of_changed_provenance()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];
        lineage.BeginReview(revision.Id, Context(minutes: 1)).ShouldBeSuccess();
        DocumentOrigin[] changed =
        [
            null!,
            revision.Origin with { SourceId = Guid.CreateVersion7() },
            revision.Origin with { SourceVersion = "build-2" },
            revision.Origin with { TemplateId = "other-template" },
            revision.Origin with { TemplateVersion = "2" },
        ];

        // Act
        var results = changed.Select(origin => lineage.Approve(
            revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked", origin, Context(minutes: 2))).ToArray();

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict));
        revision.Status.ShouldBe(DocumentLifecycleStatus.InReview);
        revision.Review.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Review_decisions_outside_their_phase_or_for_another_version_are_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];
        var generated = revision.Review.Revision;

        // Act
        var approvedDraft = lineage.Approve(revision.Id, generated, DocumentReviewLanes.Approval, "checked", revision.Origin, Context(minutes: 1));
        var returnedDraft = lineage.RequestChanges(revision.Id, generated, "revise", Context(minutes: 1));
        lineage.BeginReview(revision.Id, Context(minutes: 2)).ShouldBeSuccess();
        lineage.EditField(revision.Id, "summary", "Edited", Context(minutes: 3)).ShouldBeSuccess();
        lineage.ClearPendingAuditEntries();
        var staleReturn = lineage.RequestChanges(revision.Id, generated, "revise", Context(minutes: 4));
        var unknownLane = lineage.Approve(revision.Id, revision.Review.Revision, "legal", "checked", revision.Origin, Context(minutes: 4));
        var restarted = lineage.BeginReview(revision.Id, Context(minutes: 4));

        // Assert
        approvedDraft.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        returnedDraft.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        staleReturn.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        unknownLane.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        restarted.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        revision.Status.ShouldBe(DocumentLifecycleStatus.InReview);
        revision.UpdatedAt.ShouldBe(Now.AddMinutes(3));
        revision.Review.Entries.ShouldBeEmpty();
        lineage.PendingAuditEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sealing_rejects_incomplete_provenance_a_changed_source_and_another_review_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = Approve(lineage, lineage.Revisions[0]);
        var reviewed = revision.Review.Revision;
        var artifact = Artifact("private/release-1", [1]);

        // Act
        var incomplete = lineage.Seal(revision.Id, reviewed, artifact with { RetentionPolicyId = " " }, revision.Origin, Context(minutes: 2));
        var stale = lineage.Seal(revision.Id, reviewed, artifact, revision.Origin with { SourceVersion = "build-2" }, Context(minutes: 2));
        var otherReview = lineage.Seal(
            revision.Id, new ReviewRevision(reviewed.Number + 1, reviewed.ContentHash), artifact, revision.Origin, Context(minutes: 2));

        // Assert
        otherReview.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        incomplete.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        stale.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        revision.Artifact.ShouldBeNull();
        revision.RetentionExpiresAt.ShouldBe(Now + DraftRetention);
        lineage.HighestFinalizedRevision.ShouldBe(0);
    }

    [Fact]
    public async Task Superseded_and_voided_revisions_are_retired_and_cannot_be_edited()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await RetiredLineage(new ReleaseNoteConsumer(), ct);
        var superseded = lineage.Revisions[0];
        var voided = lineage.Revisions[1];

        // Act
        var editSuperseded = lineage.EditField(superseded.Id, "summary", "late edit", Context(minutes: 9));
        var editVoided = lineage.EditField(voided.Id, "summary", "late edit", Context(minutes: 9));

        // Assert
        editSuperseded.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        editVoided.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        lineage.Revisions.Select(revision => revision.IsRetired).ShouldBe([true, true, false]);
        superseded.Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBeNull();
        voided.Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBeNull();
    }

    [Fact]
    public async Task Only_finalized_revisions_are_superseded_by_a_newer_one_or_by_a_regeneration_requirement()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var sealing = await Generate(consumer, ct);
        var sealingDraft = sealing.Revisions[0];
        var sealingNext = sealing.Regenerate(sealingDraft.Id, sealingDraft.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 1))
            .ShouldBeSuccess();
        var marking = await Generate(consumer, ct);
        var markingDraft = marking.Revisions[0];
        var markingNext = marking.Regenerate(markingDraft.Id, markingDraft.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 1))
            .ShouldBeSuccess();

        // Act
        ApproveAndSeal(sealing, sealingNext, "private/release-2", minutes: 2);
        marking.RequireRegeneration(markingNext.Id, Context(minutes: 2));

        // Assert
        sealingDraft.Status.ShouldBe(DocumentLifecycleStatus.DraftGenerated);
        markingDraft.Status.ShouldBe(DocumentLifecycleStatus.DraftGenerated);
        marking.RequiresRegenerationOf(markingDraft).ShouldBeTrue();
        marking.RequiresRegenerationOf(sealingDraft).ShouldBeFalse();
        sealing.PendingAuditEntries.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Supersede);
        marking.PendingAuditEntries.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Supersede);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("too long")]
    public async Task Blank_or_oversized_reasons_are_refused_before_a_change(string kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var reason = kind == "too long" ? new string('r', 129) : kind;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");

        // Act
        Action withdraw = () => _ = lineage.Void(revision.Id, reason, Context(minutes: 2));

        // Assert
        withdraw.ShouldThrow<ArgumentException>();
        revision.Status.ShouldBe(DocumentLifecycleStatus.Finalized);
        revision.VoidReason.ShouldBeNull();
    }

    [Fact]
    public async Task A_regeneration_requirement_names_a_revision()
    {
        // Arrange
        var lineage = await Generate(new ReleaseNoteConsumer(), TestContext.Current.CancellationToken);

        // Act
        Action mark = () => lineage.RequireRegeneration(Guid.Empty, Context(minutes: 1));

        // Assert
        mark.ShouldThrow<ArgumentException>();
        lineage.RequiresRegeneration.ShouldBeFalse();
    }
}
