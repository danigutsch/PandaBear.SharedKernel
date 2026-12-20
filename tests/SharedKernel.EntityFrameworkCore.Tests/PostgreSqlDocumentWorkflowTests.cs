using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Npgsql;
using SharedKernel.Results;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Proves document workflow persistence against PostgreSQL.</summary>
/// <param name="fixture">The shared PostgreSQL test fixture.</param>
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlDocumentWorkflowTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Persists_restores_by_revision_and_rejects_a_stale_lineage_write()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var initial = created.ShouldBeSuccess();
        var staleLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var stale = staleLoad.ShouldBeSuccess().Lineage;
        var revision = lineage.Revisions[0];
        var artifact = Seal(lineage, revision, "release ready"u8.ToArray());

        // Act
        var saved = await database.Run(async store => await store.Save(lineage, initial.Version, ct));
        stale.BeginReview(revision.Id, Context(2)).ShouldBeSuccess();
        var staleSave = await database.Run(async store => await store.Save(stale, initial.Version, ct));
        var loaded = await database.Read(async reader => await reader.LoadByRevision(revision.Id, ct));
        var missing = await database.Read(async reader => await reader.LoadByRevision(Guid.CreateVersion7(), ct));

        // Assert
        saved.ShouldBeSuccess().Version.ShouldBe(initial.Version + 1);
        staleSave.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        missing.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        var restored = loaded.ShouldBeSuccess();
        restored.Version.ShouldBe(initial.Version + 1);
        restored.Lineage.HighestFinalizedRevision.ShouldBe(1);
        var finalized = restored.Lineage.GetRevision(revision.Id).ShouldNotBeNull();
        finalized.Status.ShouldBe(DocumentLifecycleStatus.Finalized);
        finalized.Artifact.ShouldBe(artifact);
        finalized.FinalizedAt.ShouldBe(RecordedAt.AddMinutes(1));
        finalized.RetentionExpiresAt.ShouldBeNull();
        finalized.Content.Sections.Select(section => section.Heading).ShouldBe(["Build", "Terms"]);
        finalized.Content.Branding.ShouldNotBeNull().BrandName.ShouldBe("Release office");
        finalized.Review.Entries.ShouldHaveSingleItem().ActorPseudonym.ShouldBe(Actor);
    }

    [Fact]
    public async Task A_body_written_by_revision_ID_is_committed_with_the_revision_the_host_seals()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var content = "release ready"u8.ToArray();
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var revision = lineage.Revisions[0];
        _ = Seal(lineage, revision, content);

        // Act
        var saved = await database.SaveWithBody(lineage, created.ShouldBeSuccess().Version, revision.Id, content, ct);
        var read = await database.ReadFinalizedBody(revision.Id, ct);

        // Assert
        saved.ShouldBeSuccess();
        read.ShouldNotBeNull().ShouldBe(content);
    }

    [Fact]
    public async Task A_body_staged_for_a_stale_save_is_not_committed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var content = "release ready"u8.ToArray();
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var revision = lineage.Revisions[0];
        _ = Seal(lineage, revision, content);

        // Act
        var stale = await database.SaveWithBody(lineage, created.ShouldBeSuccess().Version + 7, revision.Id, content, ct);
        var read = await database.ReadFinalizedBody(revision.Id, ct);

        // Assert
        stale.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        read.ShouldBeNull();
    }

    [Fact]
    public async Task Two_writers_sealing_the_same_revision_body_at_once_lose_as_a_stale_lineage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var content = "release ready"u8.ToArray();
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var revision = lineage.Revisions[0];
        _ = Seal(lineage, revision, content);

        // Act
        var race = await database.RaceBodies(lineage, created.ShouldBeSuccess().Version, revision.Id, content, ct);
        var read = await database.ReadFinalizedBody(revision.Id, ct);

        // Assert
        race.Won.ShouldBeSuccess();
        race.Lost.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        read.ShouldNotBeNull().ShouldBe(content);
    }

    [Fact]
    public async Task Regeneration_keeps_the_finalized_revision_current_until_its_successor_is_finalized()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var first = lineage.Revisions[0];
        _ = Seal(lineage, first, [1, 2, 3]);
        var sealedFirst = await database.Run(async store => await store.Save(lineage, created.ShouldBeSuccess().Version, ct));
        var regenerated = await Generator(source).Regenerate(lineage, first.Id, Context(3, "regenerate-1"), ct);
        var second = regenerated.ShouldBeSuccess();

        // Act
        var savedRegeneration = await database.Run(async store => await store.Save(lineage, sealedFirst.ShouldBeSuccess().Version, ct));
        var beforeFinalization = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        _ = Seal(lineage, second, [4, 5, 6], minutes: 4);
        var saved = await database.Run(async store => await store.Save(lineage, savedRegeneration.ShouldBeSuccess().Version, ct));
        var afterFinalization = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var audit = await database.ReadAudit(ct);

        // Assert
        saved.ShouldBeSuccess();
        beforeFinalization.ShouldBeSuccess().Lineage.Revisions.Select(revision => revision.Status)
            .ShouldBe([DocumentLifecycleStatus.Finalized, DocumentLifecycleStatus.DraftGenerated]);
        var current = afterFinalization.ShouldBeSuccess().Lineage;
        current.Revisions.Select(revision => revision.Status).ShouldBe([DocumentLifecycleStatus.Superseded, DocumentLifecycleStatus.Finalized]);
        current.HighestFinalizedRevision.ShouldBe(2);
        current.Revisions[0].Artifact.ShouldNotBeNull();
        audit.Select(entry => entry.Operation).ShouldBe(
        [
            DocumentLifecycleOperation.Generate, DocumentLifecycleOperation.BeginReview, DocumentLifecycleOperation.Approve,
            DocumentLifecycleOperation.Finalize, DocumentLifecycleOperation.Regenerate, DocumentLifecycleOperation.BeginReview,
            DocumentLifecycleOperation.Approve, DocumentLifecycleOperation.Finalize, DocumentLifecycleOperation.Supersede,
        ]);
        audit[4].RevisionId.ShouldBe(second.Id);
        audit[4].CorrelationId.ShouldBe("regenerate-1");
        audit[^1].RevisionId.ShouldBe(first.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rejects_unsupported_or_malformed_stored_payloads(bool futureVersion)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var version = created.ShouldBeSuccess().Version;
        await database.CorruptPayload(futureVersion, ct);
        lineage.BeginReview(lineage.Revisions[0].Id, Context(1)).ShouldBeSuccess();

        // Act
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var blockedWrite = await database.Run(async store => await store.Save(lineage, version, ct));

        // Assert
        loaded.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        blockedWrite.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
    }

    [Fact]
    public async Task Incomplete_or_contradictory_stored_records_are_reported_as_invalid()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var version = await PersistSealed(database, lineage, ct);
        FormattableString[] corruptions =
        [
            $"""UPDATE document_workflow.revisions SET "Payload" = {"null"};""",
            $"""UPDATE document_workflow.revisions SET "Payload" = {"{}"};""",
            $"""UPDATE document_workflow.revisions SET "Payload" = {"""{"Sections":[null]}"""};""",
            $"""UPDATE document_workflow.revisions SET "Payload" = {"""{"Sections":[{"Heading":"Build"}]}"""};""",
            $"""UPDATE document_workflow.revisions SET "ArtifactReference" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactName" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactLength" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactSha256" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactMediaType" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactRendererVersion" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "ArtifactRetentionPolicyId" = NULL;""",
            $"""UPDATE document_workflow.revisions SET "FinalizedAt" = NULL;""",
            $"""UPDATE document_workflow.lineages SET "HighestFinalizedRevision" = 0;""",
            $"""UPDATE document_workflow.lineages SET "Version" = 0;""",
        ];

        // Act
        var results = new List<Result<PersistedDocumentLineage>>();
        foreach (var corruption in corruptions)
        {
            results.Add(await database.LoadAfter(corruption, lineage.Id, ct));
        }

        var intact = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
        intact.ShouldBeSuccess().Version.ShouldBe(version);
    }

    [Fact]
    public async Task Content_without_branding_is_stored_and_restored_without_branding()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var branded = source.Create("ready");
        var content = new DocumentContent(branded.Language, branded.Title, branded.Sections, null);
        var lineage = DocumentLineage.Create(
            Guid.CreateVersion7(), new DocumentOrigin(Guid.CreateVersion7(), "build-1", source.TemplateId, source.TemplateVersion), content,
            DocumentReviewLanes.SingleReviewer, DraftRetention, Context()).ShouldBeSuccess();

        // Act
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        created.ShouldBeSuccess();
        var restored = loaded.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem();
        restored.Content.Branding.ShouldBeNull();
        restored.Content.Title.ShouldBe("Release note");
        restored.Review.Revision.ShouldBe(lineage.Revisions[0].Review.Revision);
    }

    [Fact]
    public async Task A_lineage_can_only_start_once_with_its_first_generated_draft()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var reviewed = await Generate(source, ct);
        reviewed.BeginReview(reviewed.Revisions[0].Id, Context(1)).ShouldBeSuccess();
        var draft = await Generate(source, ct);

        // Act
        var reviewCreate = await database.Run(async store => await store.Create(reviewed, ct));
        var created = await database.Run(async store => await store.Create(draft, ct));
        var duplicate = await database.Run(async store => await store.Create(draft, ct));
        var absent = await database.Read(async reader => await reader.Load(reviewed.Id, ct));

        // Assert
        reviewCreate.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        created.ShouldBeSuccess().Version.ShouldBe(1);
        duplicate.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        absent.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
    }

    [Fact]
    public async Task A_concurrent_committed_writer_causes_a_typed_database_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var version = created.ShouldBeSuccess().Version;
        var firstLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var secondLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var first = firstLoad.ShouldBeSuccess().Lineage;
        var second = secondLoad.ShouldBeSuccess().Lineage;
        var revisionId = lineage.Revisions[0].Id;
        first.EditField(revisionId, "summary", "first writer", Context(1)).ShouldBeSuccess();
        second.EditField(revisionId, "summary", "second writer", Context(1)).ShouldBeSuccess();

        // Act
        var race = await database.Race(first, second, version, ct);
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        race.Lost.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        race.Won.ShouldBeSuccess().Version.ShouldBe(version + 1);
        var summary = loaded.ShouldBeSuccess().Lineage.Revisions[0].Content.FindField("summary").ShouldNotBeNull();
        summary.RenderedValue.ShouldBe("second writer");
        summary.Value.ShouldBe("ready");
    }

    [Fact]
    public async Task Concurrent_regenerations_of_the_same_revision_commit_only_one_replacement()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var version = created.ShouldBeSuccess().Version;
        var firstLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var secondLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var first = firstLoad.ShouldBeSuccess().Lineage;
        var second = secondLoad.ShouldBeSuccess().Lineage;
        var firstRegeneration = await Generator(source).Regenerate(first, lineage.Revisions[0].Id, Context(1), ct);
        var secondRegeneration = await Generator(source).Regenerate(second, lineage.Revisions[0].Id, Context(1), ct);
        firstRegeneration.ShouldBeSuccess();
        var winner = secondRegeneration.ShouldBeSuccess();

        // Act
        var race = await database.Race(first, second, version, ct);
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var audit = await database.ReadAudit(ct);

        // Assert
        race.Lost.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        race.Won.ShouldBeSuccess();
        var revisions = loaded.ShouldBeSuccess().Lineage.Revisions;
        revisions.Select(revision => revision.Id).ShouldBe([lineage.Revisions[0].Id, winner.Id]);
        audit.Count(entry => entry.Operation == DocumentLifecycleOperation.Regenerate).ShouldBe(1);
    }

    [Fact]
    public async Task A_current_version_cannot_be_used_to_erase_committed_review_evidence()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var outdatedLoad = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var outdated = outdatedLoad.ShouldBeSuccess().Lineage;
        Approve(lineage, lineage.Revisions[0]);
        var current = await database.Run(async store => await store.Save(lineage, created.ShouldBeSuccess().Version, ct));
        outdated.BeginReview(outdated.Revisions[0].Id, Context(2)).ShouldBeSuccess();

        // Act
        var truncated = await database.Run(async store => await store.Save(outdated, current.ShouldBeSuccess().Version, ct));
        var restored = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        truncated.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        restored.ShouldBeSuccess().Lineage.Revisions[0].Review.Entries.ShouldHaveSingleItem().ActorPseudonym.ShouldBe(Actor);
    }

    [Fact]
    public async Task Finalized_provenance_columns_feed_the_artifact_integrity_report()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var intact = await Generate(source, ct);
        var tampered = await Generate(source, ct);
        var draft = await Generate(source, ct);
        await PersistSealed(database, intact, ct);
        await PersistSealed(database, tampered, ct);
        var createdDraft = await database.Run(async store => await store.Create(draft, ct));
        createdDraft.ShouldBeSuccess();
        var bodies = new Dictionary<Guid, byte[]>
        {
            [intact.Revisions[0].Id] = "release ready"u8.ToArray(),
            [tampered.Revisions[0].Id] = "release reads"u8.ToArray(),
            [draft.Revisions[0].Id] = "draft"u8.ToArray(),
        };

        // Act
        var report = await database.ReadIntegrity(bodies, ct);

        // Assert
        report.Count.ShouldBe(2);
        report.ShouldContain(new PostgreSqlArtifactIntegrityResult(intact.Revisions[0].Id, PostgreSqlArtifactIntegrityStatus.Intact));
        report.ShouldContain(new PostgreSqlArtifactIntegrityResult(tampered.Revisions[0].Id, PostgreSqlArtifactIntegrityStatus.DigestMismatch));
    }

    [Fact]
    public async Task Purging_expired_drafts_skips_held_lineages_and_keeps_finalized_revisions()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var abandoned = await Generate(source, ct);
        var held = await Generate(source, ct);
        var issued = await Generate(source, ct);
        var createdAbandoned = await database.Run(async store => await store.Create(abandoned, ct));
        var createdHeld = await database.Run(async store => await store.Create(held, ct));
        createdAbandoned.ShouldBeSuccess();
        createdHeld.ShouldBeSuccess();
        var issuedVersion = await PersistSealed(database, issued, ct);
        var finalized = issued.Revisions[0];
        var expiringDraft = issued.Regenerate(finalized.Id, finalized.Origin, source.Create("ready"), DraftRetention, Context(2))
            .ShouldBeSuccess();
        var savedIssued = await database.Run(async store => await store.Save(issued, issuedVersion, ct));
        var issuedBeforePurge = savedIssued.ShouldBeSuccess().Version;
        await database.PlaceHold(held.Id, ct);
        var expiry = RecordedAt + DraftRetention + TimeSpan.FromMinutes(5);

        // Act
        var early = await database.Purge(RecordedAt + DraftRetention - TimeSpan.FromMinutes(1), 10, ct);
        var purged = await database.Purge(expiry, 10, ct);
        var abandonedAfter = await database.Read(async reader => await reader.Load(abandoned.Id, ct));
        var heldAfter = await database.Read(async reader => await reader.Load(held.Id, ct));
        var issuedAfter = await database.Read(async reader => await reader.Load(issued.Id, ct));
        var audit = await database.ReadAudit(ct);

        // Assert
        early.ShouldBeSuccess().ShouldBe(new DocumentDraftPurgeResult(0, 0));
        purged.ShouldBeSuccess().ShouldBe(new DocumentDraftPurgeResult(2, 1));
        abandonedAfter.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        heldAfter.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem();
        var remaining = issuedAfter.ShouldBeSuccess();
        remaining.Version.ShouldBe(issuedBeforePurge + 1);
        remaining.Lineage.Revisions.ShouldHaveSingleItem().Id.ShouldBe(finalized.Id);
        remaining.Lineage.CanRegenerate(finalized.Id).ShouldBeTrue();
        var purgedRevisions = audit.Where(entry => entry.Operation == DocumentLifecycleOperation.PurgeDraft).Select(entry => entry.RevisionId);
        purgedRevisions.Order().ShouldBe(new[] { abandoned.Revisions[0].Id, expiringDraft.Id }.Order());
    }

    [Fact]
    public async Task A_purge_that_loses_to_a_concurrent_writer_deletes_and_audits_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        var version = created.ShouldBeSuccess().Version;
        lineage.BeginReview(lineage.Revisions[0].Id, Context(1)).ShouldBeSuccess();

        // Act
        var race = await database.RacePurge(RecordedAt + DraftRetention, lineage, version, ct);
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));
        var audit = await database.ReadAudit(ct);

        // Assert
        race.Purge.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        race.Writer.ShouldBeSuccess().Version.ShouldBe(version + 1);
        loaded.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem().Status.ShouldBe(DocumentLifecycleStatus.InReview);
        audit.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.PurgeDraft);
    }

    [Fact]
    public async Task Purging_requires_the_callers_transaction()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var guard = new RecordingDispositionHoldGuard();

        // Act
        Func<Task> purge = async () => await database.Run(async store => await store.PurgeExpiredDrafts(
            RecordedAt, 10, guard, PostgreSqlDocumentWorkflowScenario.HoldKind, Context(), ct)).AsTask();

        // Assert
        await purge.ShouldThrow<InvalidOperationException>();
        guard.Checks.ShouldBe(0);
    }
}
