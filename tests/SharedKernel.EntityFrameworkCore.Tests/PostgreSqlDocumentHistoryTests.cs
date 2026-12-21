using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using SharedKernel.Review;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Proves that a writer with the current version cannot rewrite stored document history.</summary>
/// <param name="fixture">The shared PostgreSQL fixture.</param>
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlDocumentHistoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Consistent_state_that_rewrites_a_finalized_or_reviewed_revision_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var sealedVersion = await PersistSealed(database, lineage, ct);
        var first = lineage.Revisions[0];
        var second = lineage.Regenerate(first.Id, first.Origin, source.Create("ready"), DraftRetention, Context(2)).ShouldBeSuccess();
        lineage.BeginReview(second.Id, Context(3)).ShouldBeSuccess();
        lineage.EditField(second.Id, "summary", "Edited", Context(3)).ShouldBeSuccess();
        var saved = await database.Run(async store => await store.Save(lineage, sealedVersion, ct));
        var version = saved.ShouldBeSuccess().Version;
        var snapshot = lineage.Snapshot();
        var finalized = snapshot.Revisions[0];
        var draft = snapshot.Revisions[1];
        var evidence = finalized.Review.Evidence[0];
        var nextReview = new ReviewRevision(finalized.Review.Revision.Number + 1, finalized.Review.Revision.ContentHash);
        DocumentLineageSnapshot[] rewrites =
        [
            snapshot with { HighestRevision = 1, Revisions = [finalized] },
            snapshot with { Revisions = [finalized] },
            snapshot with { Revisions = [finalized, draft with { ReplacesRevisionId = null }] },
            snapshot with { Revisions = [finalized, draft with { CreatedAt = draft.CreatedAt.AddMinutes(-1) }] },
            snapshot with { Revisions = [finalized, draft with { Status = DocumentLifecycleStatus.DraftGenerated }] },
            snapshot with { Revisions = [finalized, draft with { Review = draft.Review with { Lanes = ["legal"] } }] },
            snapshot with { Revisions = [finalized, draft with { Review = draft.Review with { Revision = new ReviewRevision(1, draft.Review.Revision.ContentHash) } }] },
            snapshot with { Revisions = [finalized with { Artifact = finalized.Artifact! with { Reference = "private/other" } }, draft] },
            snapshot with { Revisions = [finalized with { FinalizedAt = RecordedAt.AddMinutes(9) }, draft] },
            snapshot with { Revisions = [finalized with { Review = finalized.Review with { Evidence = [evidence with { ReasonCode = "rewritten" }] } }, draft] },
            snapshot with
            {
                Revisions =
                [
                    finalized with { Review = finalized.Review with { Revision = nextReview, Evidence = [evidence, evidence with { Revision = nextReview }] } },
                    draft,
                ],
            },
        ];
        var candidates = rewrites.Select(rewrite => DocumentLineage.Restore(rewrite).ShouldBeSuccess()).ToList();
        candidates.Add(await Generate(source, ct, lineage.Id));

        // Act
        var results = new List<Result<PersistedDocumentLineage>>();
        foreach (var candidate in candidates)
        {
            results.Add(await database.Run(async store => await store.Save(candidate, version, ct)));
        }

        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
        var stored = loaded.ShouldBeSuccess();
        stored.Version.ShouldBe(version);
        stored.Lineage.Revisions.Select(revision => revision.Id).ShouldBe([first.Id, second.Id]);
        stored.Lineage.Revisions[0].Artifact.ShouldBe(first.Artifact);
        stored.Lineage.Revisions[0].Review.Entries.ShouldHaveSingleItem().ReasonCode.ShouldBe("checked");
        stored.Lineage.Revisions[1].Status.ShouldBe(DocumentLifecycleStatus.InReview);
    }

    [Fact]
    public async Task A_superseded_or_voided_revision_cannot_return_to_use_or_change_its_reason()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var sealedVersion = await PersistSealed(database, lineage, ct);
        var first = lineage.Revisions[0];
        var second = lineage.Regenerate(first.Id, first.Origin, source.Create("ready"), DraftRetention, Context(2)).ShouldBeSuccess();
        _ = Seal(lineage, second, "release two"u8.ToArray(), 3);
        lineage.Void(second.Id, "administrative", Context(4)).ShouldBeSuccess();
        var saved = await database.Run(async store => await store.Save(lineage, sealedVersion, ct));
        var version = saved.ShouldBeSuccess().Version;
        var snapshot = lineage.Snapshot();
        var superseded = snapshot.Revisions[0];
        var voided = snapshot.Revisions[1];
        DocumentLineageSnapshot[] rewrites =
        [
            snapshot with { Revisions = [superseded with { Status = DocumentLifecycleStatus.Finalized }, voided] },
            snapshot with { Revisions = [superseded, voided with { Status = DocumentLifecycleStatus.Finalized, VoidReason = null }] },
            snapshot with { Revisions = [superseded, voided with { VoidReason = "rewritten" }] },
            snapshot with { Revisions = [superseded with { FinalizedAt = RecordedAt.AddMinutes(9) }, voided] },
        ];
        var candidates = rewrites.Select(rewrite => DocumentLineage.Restore(rewrite).ShouldBeSuccess()).ToArray();

        // Act
        var results = new List<Result<PersistedDocumentLineage>>();
        foreach (var candidate in candidates)
        {
            results.Add(await database.Run(async store => await store.Save(candidate, version, ct)));
        }

        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        results.ShouldAllSatisfy(result => result.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid));
        var revisions = loaded.ShouldBeSuccess().Lineage.Revisions;
        revisions.Select(revision => revision.Status).ShouldBe([DocumentLifecycleStatus.Superseded, DocumentLifecycleStatus.Voided]);
        revisions[1].VoidReason.ShouldBe("administrative");
    }

    [Fact]
    public async Task The_finalization_history_of_a_lost_artifact_cannot_be_rewound()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var created = await database.Run(async store => await store.Create(lineage, ct));
        lineage.RequireRegeneration(lineage.Revisions[0].Id, Context(1));
        var saved = await database.Run(async store => await store.Save(lineage, created.ShouldBeSuccess().Version, ct));
        var version = saved.ShouldBeSuccess().Version;
        var rewound = DocumentLineage.Restore(lineage.Snapshot() with { HighestFinalizedRevision = 0, RegenerationRequiredRevisionId = null })
            .ShouldBeSuccess();

        // Act
        var rejected = await database.Run(async store => await store.Save(rewound, version, ct));
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        rejected.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        var stored = loaded.ShouldBeSuccess().Lineage;
        stored.HighestFinalizedRevision.ShouldBe(1);
        stored.RequiresRegeneration.ShouldBeTrue();
    }

    [Fact]
    public async Task A_purged_draft_cannot_be_written_back_by_an_outdated_lineage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var database = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct);
        var source = new ReleaseDocumentSource();
        var lineage = await Generate(source, ct);
        var sealedVersion = await PersistSealed(database, lineage, ct);
        var first = lineage.Revisions[0];
        lineage.Regenerate(first.Id, first.Origin, source.Create("ready"), DraftRetention, Context(2)).ShouldBeSuccess();
        var saved = await database.Run(async store => await store.Save(lineage, sealedVersion, ct));
        saved.ShouldBeSuccess();
        var purged = await database.Purge(RecordedAt + DraftRetention + TimeSpan.FromMinutes(5), 10, ct);
        purged.ShouldBeSuccess().Purged.ShouldBe(1);
        var current = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Act
        var rejected = await database.Run(async store => await store.Save(lineage, current.ShouldBeSuccess().Version, ct));
        var loaded = await database.Read(async reader => await reader.Load(lineage.Id, ct));

        // Assert
        rejected.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        loaded.ShouldBeSuccess().Lineage.Revisions.ShouldHaveSingleItem().Id.ShouldBe(first.Id);
        loaded.ShouldBeSuccess().Lineage.HighestRevision.ShouldBe(2);
    }
}
