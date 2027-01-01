using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Proves how unfinalized revisions and the host rows that belong to them leave the store.</summary>
/// <param name="fixture">The shared PostgreSQL test fixture.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlDocumentDraftRemovalTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Held_drafts_that_expired_first_do_not_stop_the_purge_of_the_others()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var firstHeld = await Generate(source, ct);
        var secondHeld = await Generate(source, ct);
        foreach (var held in new[] { firstHeld, secondHeld })
        {
            var stored = await database.Run(async store => await store.Create(held, ct));
            stored.ShouldBeSuccess();
            await database.PlaceHold(held.Id, ct);
        }

        var later = DocumentLineage.Create(
            Guid.CreateVersion7(), firstHeld.Revisions[0].Origin, source.Create("ready"), DocumentReviewLanes.SingleReviewer,
            DraftRetention + TimeSpan.FromMinutes(1), Context()).ShouldBeSuccess();
        var createdLater = await database.Run(async store => await store.Create(later, ct));
        createdLater.ShouldBeSuccess();
        var now = RecordedAt + DraftRetention + TimeSpan.FromMinutes(5);

        // Act
        var first = await database.Purge(now, 1, ct);
        var second = await database.Purge(now, 1, ct);
        var remaining = await database.Read(reader => ValueTask.FromResult(reader.Revisions.Select(revision => revision.LineageId).ToArray()));

        // Assert
        first.ShouldBeSuccess().ShouldBe(new DocumentDraftPurgeResult(1, 2));
        second.ShouldBeSuccess().ShouldBe(new DocumentDraftPurgeResult(0, 2));
        remaining.Order().ShouldBe(new[] { firstHeld.Id, secondHeld.Id }.Order());
    }

    [Fact]
    public async Task Discarding_removes_only_unfinalized_revisions_and_records_the_reason()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var issued = await Generate(source, ct);
        var abandoned = await Generate(source, ct);
        var issuedVersion = await PersistSealed(database, issued, ct);
        var finalized = issued.Revisions[0];
        var draft = issued.Regenerate(finalized.Id, finalized.Origin, source.Create("ready"), DraftRetention, Context(2)).ShouldBeSuccess();
        var saved = await database.Run(async store => await store.Save(issued, issuedVersion, ct));
        var createdAbandoned = await database.Run(async store => await store.Create(abandoned, ct));
        createdAbandoned.ShouldBeSuccess();
        Guid[] selected = [finalized.Id, draft.Id, abandoned.Revisions[0].Id, Guid.CreateVersion7()];

        // Act
        var discarded = await database.Run(async store => await store.DiscardDrafts(selected, "erasure", Context(3), ct));
        var repeated = await database.Run(async store => await store.DiscardDrafts(selected, "erasure", Context(4), ct));
        var issuedAfter = await database.Read(async reader => await reader.Load(issued.Id, ct));
        var abandonedAfter = await database.Read(async reader => await reader.Load(abandoned.Id, ct));
        var audit = await database.ReadAudit(ct);

        // Assert
        discarded.ShouldBeSuccess().ShouldBe(2);
        repeated.ShouldBeSuccess().ShouldBe(0);
        var remaining = issuedAfter.ShouldBeSuccess();
        remaining.Lineage.Revisions.ShouldHaveSingleItem().Id.ShouldBe(finalized.Id);
        remaining.Version.ShouldBe(saved.ShouldBeSuccess().Version + 1);
        abandonedAfter.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        var entries = audit.Where(entry => entry.Operation == DocumentLifecycleOperation.DiscardDraft).ToArray();
        entries.Select(entry => entry.RevisionId).Order().ShouldBe(new[] { draft.Id, abandoned.Revisions[0].Id }.Order());
        entries.ShouldAllSatisfy(entry => entry.ReasonCode.ShouldBe("erasure"));
    }

    [Fact]
    public async Task Host_rows_leave_with_their_revision_or_lineage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var issued = await Generate(source, ct);
        var abandoned = await Generate(source, ct);
        await PersistSealed(database, issued, ct);
        var createdAbandoned = await database.Run(async store => await store.Create(abandoned, ct));
        createdAbandoned.ShouldBeSuccess();
        foreach (var lineage in new[] { issued, abandoned })
        {
            await database.Shelve(new DocumentShelfMark { LineageId = lineage.Id, RevisionId = lineage.Revisions[0].Id }, ct);
        }

        // Act
        var discarded = await database.Run(async store => await store.DiscardDrafts([abandoned.Revisions[0].Id], "erasure", Context(3), ct));
        var shelved = await database.ReadShelvedRevisions(ct);

        // Assert
        discarded.ShouldBeSuccess().ShouldBe(1);
        shelved.ShouldBe([issued.Revisions[0].Id]);
    }

    [Fact]
    public async Task Records_describe_lineages_and_revisions_without_their_content()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var version = await PersistSealed(database, lineage, ct);
        var revision = lineage.Revisions[0];
        var artifact = revision.Artifact.ShouldNotBeNull();

        // Act
        var lineages = await database.Read(reader => ValueTask.FromResult(reader.Lineages.Where(row => row.SourceId == lineage.SourceId).ToArray()));
        var revisions = await database.Read(reader => ValueTask.FromResult(
            reader.Revisions.Where(row => row.Status == DocumentLifecycleStatus.Finalized && row.FinalizedAt != null).ToArray()));

        // Assert
        lineages.ShouldHaveSingleItem().ShouldBe(new DocumentLineageRecord
        {
            Id = lineage.Id,
            SourceId = lineage.SourceId,
            HighestRevision = 1,
            HighestFinalizedRevision = 1,
            RegenerationRequiredRevisionId = null,
            Version = version,
        });
        revisions.ShouldHaveSingleItem().ShouldBe(new DocumentRevisionRecord
        {
            Id = revision.Id,
            LineageId = lineage.Id,
            Number = 1,
            ReplacesRevisionId = null,
            Status = DocumentLifecycleStatus.Finalized,
            CreatedAt = revision.CreatedAt,
            UpdatedAt = revision.UpdatedAt,
            RetentionExpiresAt = null,
            FinalizedAt = revision.FinalizedAt,
            ArtifactName = artifact.Name,
            ArtifactLength = artifact.Length,
            ArtifactSha256 = artifact.Sha256,
        });
    }
}
