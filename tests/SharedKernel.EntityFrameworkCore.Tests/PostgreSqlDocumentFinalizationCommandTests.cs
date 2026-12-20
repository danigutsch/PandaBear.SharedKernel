using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using SharedKernel.Review;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Proves transaction, audit and durable replay for a neutral release document.</summary>
/// <param name="fixture">The shared PostgreSQL fixture.</param>
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlDocumentFinalizationCommandTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Replay_returns_the_original_receipt_after_the_revision_is_voided()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var command = ToRequest(approved);

        // Act
        var result = await scenario.Finalize(command, ct);
        var receipt = result.ShouldBeSuccess();
        var loaded = await scenario.Read(async reader => await reader.LoadByRevision(command.RevisionId, ct));
        var finalized = loaded.ShouldBeSuccess();
        var revision = finalized.Lineage.GetRevision(command.RevisionId).ShouldNotBeNull();
        var finalizedStatus = revision.Status;
        finalized.Lineage.Void(command.RevisionId, "administrative", Context(5)).ShouldBeSuccess();
        var voided = await scenario.Run(async store => await store.Save(finalized.Lineage, finalized.Version, ct));
        var replay = await scenario.Finalize(command, ct);
        var changedVersion = await scenario.Finalize(command with { ExpectedVersion = command.ExpectedVersion + 1 }, ct);
        var changedActor = await scenario.Finalize(command with { ActorPseudonym = "another-operator" }, ct);
        var audit = await scenario.ReadAudit(ct);

        // Assert
        receipt.ShouldBe(new DocumentFinalizationReceipt(
            approved.Lineage.Id, command.RevisionId, 1, approved.Version + 1, "private/release-1"));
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
            approved.Lineage.Id, command.RevisionId, 1, DocumentLifecycleOperation.Finalize, Actor, Correlation, null, RecordedAt.UtcDateTime));
        audit[^1].Operation.ShouldBe(DocumentLifecycleOperation.Void);
        audit[^1].ReasonCode.ShouldBe("administrative");
        artifacts.Writes.ShouldBe(1);
        command.ToString().ShouldNotContain("private-client-token", StringComparison.Ordinal);
        receipt.ToString().ShouldNotContain(receipt.ArtifactReference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stale_version_rolls_back_the_claim_and_allows_retry()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var command = ToRequest(approved);

        // Act
        var conflict = await scenario.Finalize(command with { ExpectedVersion = command.ExpectedVersion + 1 }, ct);
        var retry = await scenario.Finalize(command, ct);
        var audit = await scenario.ReadAudit(ct);

        // Assert
        conflict.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        retry.ShouldBeSuccess().Version.ShouldBe(approved.Version + 1);
        audit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
        artifacts.Writes.ShouldBe(1);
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
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);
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
        var rejected = await scenario.Finalize(incomplete, ct);
        var unchanged = await scenario.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var audit = await scenario.ReadAudit(ct);

        // Assert
        rejected.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        unchanged.ShouldBeSuccess().Lineage.Revisions[0].Status.ShouldBe(DocumentLifecycleStatus.Approved);
        unchanged.ShouldBeSuccess().Version.ShouldBe(approved.Version);
        audit.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
        artifacts.Writes.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_missing_revision_or_mismatched_approval_rolls_back_the_claim(bool missingRevision)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);
        var invalid = missingRevision
            ? request with { RevisionId = Guid.CreateVersion7() }
            : request with { Reviewed = new ReviewRevision(request.Reviewed.Number + 1, request.Reviewed.ContentHash) };
        var expectedStatus = missingRevision ? ResultStatus.NotFound : ResultStatus.Conflict;
        var expectedCode = missingRevision ? ResultErrorCodes.NotFound : ResultErrorCodes.Conflict;

        // Act
        var rejected = await scenario.Finalize(invalid, ct);
        var unchanged = await scenario.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var auditBeforeRetry = await scenario.ReadAudit(ct);
        var retry = await scenario.Finalize(request, ct);
        var committedAudit = await scenario.ReadAudit(ct);

        // Assert
        rejected.ShouldBeFailure(expectedStatus, expectedCode);
        unchanged.ShouldBeSuccess().Lineage.Revisions[0].Status.ShouldBe(DocumentLifecycleStatus.Approved);
        unchanged.ShouldBeSuccess().Version.ShouldBe(approved.Version);
        auditBeforeRetry.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
        retry.ShouldBeSuccess().Version.ShouldBe(approved.Version + 1);
        committedAudit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
        artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task Replay_reports_a_corrupt_committed_revision_without_rerendering()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);
        var committed = await scenario.Finalize(request, ct);
        committed.ShouldBeSuccess();
        await scenario.CorruptPayload(futureVersion: true, ct);

        // Act
        var replay = await scenario.Finalize(request, ct);
        var audit = await scenario.ReadAudit(ct);

        // Assert
        replay.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        audit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
        artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task Finalization_requires_the_hosts_transaction()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);

        // Act
        Func<Task> finalize = async () => await scenario.FinalizeWithoutTransaction(request, ct);
        await finalize.ShouldThrow<InvalidOperationException>();
        var unchanged = await scenario.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));

        // Assert
        unchanged.ShouldBeSuccess().Version.ShouldBe(approved.Version);
        artifacts.Writes.ShouldBe(0);
    }

    [Fact]
    public async Task Replay_after_a_partial_restore_reports_that_the_artifact_is_not_recoverable()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);
        var committed = await scenario.Finalize(request, ct);
        committed.ShouldBeSuccess();
        await scenario.RewindVersion(approved.Lineage.Id, approved.Version, ct);

        // Act
        var replay = await scenario.Finalize(request, ct);

        // Assert
        replay.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        artifacts.Writes.ShouldBe(1);
    }

    [Fact]
    public async Task A_review_withdrawn_during_artifact_storage_wins_over_the_finalization()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var request = ToRequest(approved);
        approved.Lineage.RequestChanges(request.RevisionId, request.Reviewed, "withdrawn", Context(2)).ShouldBeSuccess();
        artifacts.DuringWrite = async token =>
        {
            var withdrawn = await scenario.Run(async store => await store.Save(approved.Lineage, approved.Version, token));
            withdrawn.ShouldBeSuccess();
        };

        // Act
        var lost = await scenario.Finalize(request, ct);
        var loaded = await scenario.Read(async reader => await reader.LoadByRevision(request.RevisionId, ct));
        var audit = await scenario.ReadAudit(ct);

        // Assert
        lost.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        var revision = loaded.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem();
        revision.Status.ShouldBe(DocumentLifecycleStatus.ChangesRequested);
        revision.Artifact.ShouldBeNull();
        audit[^1].Operation.ShouldBe(DocumentLifecycleOperation.RequestChanges);
        audit.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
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
        Func<Task> send = async () => await scenario.Finalize(command, ct).AsTask();
        var failure = await send.ShouldThrow<InvalidOperationException>();
        var restored = await scenario.Read(async reader => await reader.LoadByRevision(command.RevisionId, ct));
        var rolledBackAudit = await scenario.ReadAudit(ct);
        var retry = await scenario.Finalize(command, ct);
        var replay = await scenario.Finalize(command, ct);
        var committedAudit = await scenario.ReadAudit(ct);

        // Assert
        failure.Message.ShouldBe("Simulated audit write failure.");
        restored.ShouldBeSuccess().Lineage.Revisions[0].Status.ShouldBe(DocumentLifecycleStatus.Approved);
        restored.ShouldBeSuccess().Version.ShouldBe(approved.Version);
        rolledBackAudit.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
        replay.ShouldBeSuccess().ShouldBe(retry.ShouldBeSuccess());
        committedAudit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_delivery_only_renders_and_audits_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        await using var scenario = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        var approved = await PersistApproved(source, scenario, ct);
        var command = ToRequest(approved);

        // Act
        var responses = await Task.WhenAll(scenario.Finalize(command, ct).AsTask(), scenario.Finalize(command, ct).AsTask());
        var audit = await scenario.ReadAudit(ct);

        // Assert
        responses[0].ShouldBeSuccess().ShouldBe(responses[1].ShouldBeSuccess());
        audit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
        artifacts.Writes.ShouldBe(1);
    }
}
