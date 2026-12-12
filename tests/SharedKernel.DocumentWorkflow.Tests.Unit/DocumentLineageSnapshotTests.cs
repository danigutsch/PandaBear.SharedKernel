using static SharedKernel.DocumentWorkflow.Tests.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests;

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
        copy.Snapshot().ToString().ShouldNotContain("Release", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forged_or_inconsistent_state_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var snapshot = (await RetiredLineage(new ReleaseNoteConsumer(), ct)).Snapshot();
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
    public async Task A_regeneration_requirement_survives_a_round_trip()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        lineage.RequireRegeneration(revision.Id, Context(minutes: 2)).ShouldBeSuccess();

        // Act
        var restored = DocumentLineage.Restore(lineage.Snapshot()).ShouldBeSuccess();

        // Assert
        restored.RegenerationRequiredRevisionId.ShouldBe(revision.Id);
        restored.RequiresRegenerationOf(restored.Revisions[0]).ShouldBeTrue();
        restored.CanRegenerate(revision.Id).ShouldBeTrue();
    }
}
