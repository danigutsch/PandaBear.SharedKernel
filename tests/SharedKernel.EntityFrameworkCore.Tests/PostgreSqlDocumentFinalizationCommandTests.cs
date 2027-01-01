using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using SharedKernel.Review;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Proves transaction, audit and durable replay for a neutral release document.</summary>
/// <param name="fixture">The shared PostgreSQL fixture.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlDocumentFinalizationCommandTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Replay_returns_the_original_receipt_after_the_revision_is_voided()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var command = release.Request;

        // Act
        var result = await release.Workflow.Finalize(command, ct);
        var receipt = result.ShouldBeSuccess();
        var loaded = await release.Workflow.Read(async reader => await reader.LoadByRevision(command.RevisionId, ct));
        var finalized = loaded.ShouldBeSuccess();
        var revision = finalized.Lineage.GetRevision(command.RevisionId).ShouldNotBeNull();
        var finalizedStatus = revision.Status;
        finalized.Lineage.Void(command.RevisionId, "administrative", Context(5)).ShouldBeSuccess();
        var voided = await release.Workflow.Run(async store => await store.Save(finalized.Lineage, finalized.Version, ct));
        var replay = await release.Workflow.Finalize(command, ct);
        var changedVersion = await release.Workflow.Finalize(command with { ExpectedVersion = command.ExpectedVersion + 1 }, ct);
        var changedActor = await release.Workflow.Finalize(command with { ActorPseudonym = "another-operator" }, ct);
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        receipt.ShouldBe(new DocumentFinalizationReceipt(
            release.Approved.Lineage.Id, command.RevisionId, 1, release.Approved.Version + 1, "private/release-1"));
        finalizedStatus.ShouldBe(DocumentLifecycleStatus.Finalized);
        revision.Artifact.ShouldNotBeNull().Name.ShouldBe($"document-{command.RevisionId:N}-r1.txt");
        revision.Artifact.RendererVersion.ShouldBe("release-renderer-1");
        revision.Artifact.RetentionPolicyId.ShouldBe("release-retention-1");
        revision.Artifact.Length.ShouldBe("release ready"u8.Length);
        voided.ShouldBeSuccess().Version.ShouldBe(receipt.Version + 1);
        replay.ShouldBeSuccess().ShouldBe(receipt);
        changedVersion.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        changedActor.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        var finalization = audit.ShouldHaveSingleItem(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
        finalization.ShouldBe(new DocumentLifecycleAuditEntry(
            release.Approved.Lineage.Id, command.RevisionId, 1, DocumentLifecycleOperation.Finalize, Actor, Correlation, null, RecordedAt.UtcDateTime));
        audit[^1].Operation.ShouldBe(DocumentLifecycleOperation.Void);
        audit[^1].ReasonCode.ShouldBe("administrative");
        release.Artifacts.Writes.ShouldBe(1);
        command.ToString().ShouldNotContain("private-client-token", StringComparison.Ordinal);
        receipt.ToString().ShouldNotContain(receipt.ArtifactReference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stale_version_rolls_back_the_claim_and_allows_retry()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var command = release.Request;

        // Act
        var conflict = await release.Workflow.Finalize(command with { ExpectedVersion = command.ExpectedVersion + 1 }, ct);
        var retry = await release.Workflow.Finalize(command, ct);
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        conflict.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        retry.ShouldBeSuccess().Version.ShouldBe(release.Approved.Version + 1);
        audit.ShouldRecordOneFinalization();
        release.Artifacts.Writes.ShouldBe(1);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("version")]
    [InlineData("version-overflow")]
    [InlineData("review")]
    [InlineData("actor")]
    [InlineData("correlation")]
    [InlineData("key")]
    public async Task An_incomplete_request_leaves_the_approved_revision_unchanged(string missing)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;
        var incomplete = missing switch
        {
            "revision" => request with { RevisionId = Guid.Empty },
            "version" => request with { ExpectedVersion = 0 },
            "version-overflow" => request with { ExpectedVersion = long.MaxValue },
            "review" => request with { Reviewed = null! },
            "actor" => request with { ActorPseudonym = " " },
            "correlation" => request with { CorrelationId = new string('c', 129) },
            "key" => request with { IdempotencyKey = default },
            _ => throw new ArgumentOutOfRangeException(nameof(missing), missing, null),
        };

        // Act
        var rejected = await release.Workflow.Finalize(incomplete, ct);
        var unchanged = await release.Workflow.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        rejected.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        unchanged.ShouldStillBeApprovedAt(release.Approved.Version);
        audit.ShouldRecordNoFinalization();
        release.Artifacts.Writes.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_missing_revision_or_mismatched_approval_rolls_back_the_claim(bool missingRevision)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;
        var invalid = missingRevision
            ? request with { RevisionId = Guid.CreateVersion7() }
            : request with { Reviewed = new ReviewRevision(request.Reviewed.Number + 1, request.Reviewed.ContentHash) };
        var expectedStatus = missingRevision ? ResultStatus.NotFound : ResultStatus.Conflict;
        var expectedCode = missingRevision ? ResultErrorCodes.NotFound : ResultErrorCodes.Conflict;

        // Act
        var rejected = await release.Workflow.Finalize(invalid, ct);
        var unchanged = await release.Workflow.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var auditBeforeRetry = await release.Workflow.ReadAudit(ct);
        var retry = await release.Workflow.Finalize(request, ct);
        var committedAudit = await release.Workflow.ReadAudit(ct);

        // Assert
        rejected.ShouldBeFailure(expectedStatus, expectedCode);
        unchanged.ShouldStillBeApprovedAt(release.Approved.Version);
        auditBeforeRetry.ShouldRecordNoFinalization();
        retry.ShouldBeSuccess().Version.ShouldBe(release.Approved.Version + 1);
        committedAudit.ShouldRecordOneFinalization();
        release.Artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task Replay_reports_a_corrupt_committed_revision_without_rerendering()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;
        var committed = await release.Workflow.Finalize(request, ct);
        committed.ShouldBeSuccess();
        await release.Workflow.CorruptPayload(futureVersion: true, ct);

        // Act
        var replay = await release.Workflow.Finalize(request, ct);
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        replay.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        audit.ShouldRecordOneFinalization();
        release.Artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task Finalization_requires_the_hosts_transaction()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;

        // Act
        await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await release.Workflow.FinalizeWithoutTransaction(request, ct));
        var unchanged = await release.Workflow.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));

        // Assert
        unchanged.ShouldBeSuccess().Version.ShouldBe(release.Approved.Version);
        release.Artifacts.Writes.ShouldBe(0);
    }

    [Fact]
    public async Task Replay_after_a_partial_restore_reports_that_the_artifact_is_not_recoverable()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;
        var committed = await release.Workflow.Finalize(request, ct);
        committed.ShouldBeSuccess();
        await release.Workflow.RewindVersion(release.Approved.Lineage.Id, release.Approved.Version, ct);

        // Act
        var replay = await release.Workflow.Finalize(request, ct);

        // Assert
        replay.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        release.Artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task A_review_withdrawn_during_artifact_storage_wins_over_the_finalization()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var request = release.Request;
        release.Approved.Lineage.RequestChanges(request.RevisionId, request.Reviewed, "withdrawn", Context(2)).ShouldBeSuccess();
        release.Artifacts.DuringWrite = async ct =>
        {
            var withdrawn = await release.Workflow.Run(async store => await store.Save(release.Approved.Lineage, release.Approved.Version, ct));
            withdrawn.ShouldBeSuccess();
        };

        // Act
        var lost = await release.Workflow.Finalize(request, ct);
        var loaded = await release.Workflow.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        lost.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        var revision = loaded.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem();
        revision.Status.ShouldBe(DocumentLifecycleStatus.ChangesRequested);
        revision.Artifact.ShouldBeNull();
        audit[^1].Operation.ShouldBe(DocumentLifecycleOperation.RequestChanges);
        audit.ShouldRecordNoFinalization();
    }

    [Fact]
    public async Task An_audit_exception_rolls_back_saved_metadata_and_the_idempotency_claim()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(
            fixture, ct, Finalizer(source, new ReleaseDocumentArtifactStore()), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var command = ToRequest(approved);
        scenario.FailNextAudit();

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await scenario.Finalize(command, ct).AsTask());
        var restored = await scenario.Read(async reader => await reader.LoadByRevision(command.RevisionId, ct));
        var rolledBackAudit = await scenario.ReadAudit(ct);
        var retry = await scenario.Finalize(command, ct);
        var replay = await scenario.Finalize(command, ct);
        var committedAudit = await scenario.ReadAudit(ct);

        // Assert
        failure.Message.ShouldBe("Simulated audit write failure.");
        restored.ShouldStillBeApprovedAt(approved.Version);
        rolledBackAudit.ShouldRecordNoFinalization();
        replay.ShouldBeSuccess().ShouldBe(retry.ShouldBeSuccess());
        committedAudit.ShouldRecordOneFinalization();
    }

    [Fact]
    public async Task Concurrent_delivery_only_renders_and_audits_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var release = await ApprovedReleaseDocumentScenario.Create(fixture, ct);
        var command = release.Request;

        // Act
        var responses = await Task.WhenAll(release.Workflow.Finalize(command, ct).AsTask(), release.Workflow.Finalize(command, ct).AsTask());
        var audit = await release.Workflow.ReadAudit(ct);

        // Assert
        responses[0].ShouldBeSuccess().ShouldBe(responses[1].ShouldBeSuccess());
        audit.ShouldRecordOneFinalization();
        release.Artifacts.Writes.ShouldBe(1);
    }
}
