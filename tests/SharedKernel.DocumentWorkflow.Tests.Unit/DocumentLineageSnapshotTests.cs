using static SharedKernel.DocumentWorkflow.Tests.Unit.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Verifies that stored lineage state restores only when its records agree.</summary>
public sealed class DocumentLineageSnapshotTests
{
    [Fact]
    public async Task A_lineage_with_retired_and_finalized_revisions_round_trips()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await RetiredLineage(new ReleaseNoteConsumer(), ct);

        // Act
        var restored = DocumentLineage.Restore(lineage.Snapshot());

        // Assert
        var copy = restored.ShouldBeSuccess();
        var original = lineage.Snapshot();
        var copied = copy.Snapshot();
        copied.HighestRevision.ShouldBe(original.HighestRevision);
        copied.HighestFinalizedRevision.ShouldBe(original.HighestFinalizedRevision);
        copied.Revisions.Select(revision => revision.Id).ShouldBe(original.Revisions.Select(revision => revision.Id));
        copied.Revisions.Select(revision => revision.Artifact).ShouldBe(original.Revisions.Select(revision => revision.Artifact));
        copied.Revisions.Select(revision => revision.Review.Revision).ShouldBe(original.Revisions.Select(revision => revision.Review.Revision));
        copied.Revisions[2].Content.FindField("summary").ShouldNotBeNull().StaffOverride.ShouldBe("Edited");
        copy.Revisions.Select(revision => revision.Status).ShouldBe(
        [
            DocumentLifecycleStatus.Superseded, DocumentLifecycleStatus.Voided, DocumentLifecycleStatus.InReview,
        ]);
        copy.PendingAuditEntries.ShouldBeEmpty();
        copy.Revisions[2].ToString().ShouldNotContain("Edited", StringComparison.Ordinal);
        copy.Snapshot().ToString().ShouldNotContain("Release", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forged_or_inconsistent_state_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await RetiredLineage(new ReleaseNoteConsumer(), ct);
        var snapshot = lineage.Snapshot();
        var revisions = snapshot.Revisions;
        var voided = revisions[1];
        var draft = revisions[2];
        DocumentLineageSnapshot[] forged =
        [
            snapshot with { Revisions = [] },
            snapshot with { HighestFinalizedRevision = 1 },
            snapshot with { HighestRevision = 2 },
            snapshot with { SourceId = Guid.CreateVersion7() },
            snapshot with { RegenerationRequiredRevisionId = Guid.Empty },
            snapshot with { Revisions = [revisions[0], voided, draft with { Number = 2 }] },
            snapshot with { Revisions = [revisions[0], voided, draft with { ReplacesRevisionId = revisions[0].Id }] },
            snapshot with { Revisions = [revisions[0], voided with { VoidReason = null }, draft] },
            snapshot with { Revisions = [revisions[0], voided with { Status = DocumentLifecycleStatus.Finalized, VoidReason = null }, draft with { Status = DocumentLifecycleStatus.Finalized }] },
            snapshot with { Revisions = [revisions[0], voided with { Artifact = null }, draft] },
            snapshot with { Revisions = [revisions[0], voided with { Artifact = voided.Artifact! with { Sha256 = new string('A', 64) } }, draft] },
            snapshot with { Revisions = [revisions[0], voided with { RetentionExpiresAt = Now }, draft] },
            snapshot with { Revisions = [revisions[0], voided, draft with { Status = DocumentLifecycleStatus.Approved }] },
            snapshot with { Revisions = [revisions[0], voided, draft with { Origin = draft.Origin with { SourceVersion = "build-9" } }] },
            snapshot with { Revisions = [revisions[0], voided, draft with { UpdatedAt = draft.CreatedAt.AddMinutes(-1) }] },
        ];

        // Act
        var results = forged.Select(DocumentLineage.Restore).ToArray();
        var missing = DocumentLineage.Restore(null);

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
        missing.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
    }

    [Fact]
    public async Task A_lineage_with_invalid_counters_or_duplicate_revisions_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await RetiredLineage(new ReleaseNoteConsumer(), ct);
        var snapshot = lineage.Snapshot();
        DocumentLineageSnapshot[] forged =
        [
            snapshot with { Id = Guid.Empty },
            snapshot with { Id = Guid.CreateVersion7() },
            snapshot with { SourceId = Guid.Empty },
            snapshot with { HighestRevision = 0 },
            snapshot with { HighestFinalizedRevision = -1 },
            snapshot with { HighestFinalizedRevision = snapshot.HighestRevision + 1 },
            snapshot with { Revisions = snapshot.Revisions.Add(null!) },
            snapshot with { Revisions = snapshot.Revisions.Add(snapshot.Revisions[2]) },
        ];

        // Act
        var results = forged.Select(DocumentLineage.Restore).ToArray();

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
    }

    [Fact]
    public async Task A_revision_with_incomplete_identity_provenance_or_records_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await RetiredLineage(new ReleaseNoteConsumer(), ct);
        var snapshot = lineage.Snapshot();
        var draft = snapshot.Revisions[2];
        var voided = snapshot.Revisions[1];
        DocumentRevisionSnapshot[] forgedDrafts =
        [
            draft with { Id = Guid.Empty },
            draft with { LineageId = Guid.Empty },
            draft with { Number = 0 },
            draft with { ReplacesRevisionId = Guid.Empty },
            draft with { ReplacesRevisionId = draft.Id },
            draft with { Origin = null! },
            draft with { Origin = draft.Origin with { TemplateVersion = "" } },
            draft with { Content = null! },
            draft with { Review = null! },
            draft with { RetentionExpiresAt = null },
            draft with { FinalizedAt = Now },
            draft with { VoidReason = "administrative" },
            draft with { Status = DocumentLifecycleStatus.ChangesRequested },
            draft with { Status = (DocumentLifecycleStatus)99 },
        ];
        DocumentRevisionSnapshot[] forgedVoided =
        [
            voided with { VoidReason = new string('r', 129) },
            voided with { Review = voided.Review with { Evidence = [] } },
        ];

        // Act
        var drafts = forgedDrafts.Select(forged => DocumentLineage.Restore(snapshot with { Revisions = snapshot.Revisions.SetItem(2, forged) }));
        var retired = forgedVoided.Select(forged => DocumentLineage.Restore(snapshot with { Revisions = snapshot.Revisions.SetItem(1, forged) }));

        // Assert
        drafts.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
        retired.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
    }

    [Fact]
    public async Task A_reviewed_revision_restores_only_in_the_phase_of_its_evidence()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var lineage = await Generate(new ReleaseNoteConsumer(), ct);
        var revision = lineage.Revisions[0];
        lineage.BeginReview(revision.Id, Context(minutes: 1)).ShouldBeSuccess();
        lineage.RequestChanges(revision.Id, revision.Review.Revision, "revise", Context(minutes: 2)).ShouldBeSuccess();
        var snapshot = lineage.Snapshot();
        var returned = snapshot.Revisions[0];
        var approved = await Generate(new ReleaseNoteConsumer(), ct);
        Approve(approved, approved.Revisions[0]);
        var approvedSnapshot = approved.Snapshot();

        // Act
        var restored = DocumentLineage.Restore(snapshot);
        var asDraft = DocumentLineage.Restore(snapshot with { Revisions = [returned with { Status = DocumentLifecycleStatus.DraftGenerated }] });
        var asReview = DocumentLineage.Restore(snapshot with { Revisions = [returned with { Status = DocumentLifecycleStatus.InReview }] });
        var approvedAsReview = DocumentLineage.Restore(
            approvedSnapshot with { Revisions = [approvedSnapshot.Revisions[0] with { Status = DocumentLifecycleStatus.InReview }] });

        // Assert
        approvedAsReview.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        restored.ShouldBeSuccess().Revisions[0].Status.ShouldBe(DocumentLifecycleStatus.ChangesRequested);
        asDraft.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        asReview.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
    }

    [Fact]
    public async Task A_regeneration_requirement_survives_a_round_trip()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        lineage.RequireRegeneration(revision.Id, Context(minutes: 2));

        // Act
        var restored = DocumentLineage.Restore(lineage.Snapshot()).ShouldBeSuccess();

        // Assert
        restored.RegenerationRequiredRevisionId.ShouldBe(revision.Id);
        restored.RequiresRegenerationOf(restored.Revisions[0]).ShouldBeTrue();
        restored.CanRegenerate(revision.Id).ShouldBeTrue();
    }
}
