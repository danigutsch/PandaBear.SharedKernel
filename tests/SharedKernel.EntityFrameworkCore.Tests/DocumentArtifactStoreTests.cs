using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests that the EF artifact store keeps sealed bytes with their revision and that the reader verifies them.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.DocumentWorkflowCapability)]
public sealed class DocumentArtifactStoreTests
{
    [Fact]
    public async Task A_finalized_artifact_is_stored_with_its_revision_and_read_back_verified()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var draft = await StoredDocumentDraft.Created(ct);
        Approve(draft.Lineage, draft.Revision);

        // Act
        var finalized = await draft.Run(async provider =>
        {
            var finalizer = new DocumentFinalizer<string>(
                Generator(draft.Source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var sealedRevision = await finalizer.FinalizeRevision(draft.Lineage, draft.Revision.Id, draft.Revision.Review.Revision, Context(2), ct);
            sealedRevision.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>()
                .Save(draft.Lineage, draft.CreatedVersion, ct);
        });
        var content = await draft.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(draft.Revision.Id, ct));

        // Assert
        finalized.ShouldBeSuccess();
        draft.Lineage.GetRevision(draft.Revision.Id).ShouldNotBeNull().Artifact.ShouldNotBeNull().Reference.ShouldBe(draft.Revision.Id.ToString("N"));
        content.ShouldNotBeNull().ShouldBe("release ready"u8.ToArray());
    }

    [Fact]
    public async Task A_second_write_for_the_same_revision_is_a_conflict_and_a_missing_body_reads_as_null()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var draft = await StoredDocumentDraft.Created(ct);
        Approve(draft.Lineage, draft.Revision);
        var approved = await draft.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>()
            .Save(draft.Lineage, draft.CreatedVersion, ct));
        approved.ShouldBeSuccess();

        // Act
        var second = await draft.Run(async provider =>
        {
            var reader = provider.GetRequiredService<DocumentWorkflowReader<DocumentWorkflowStorageTestContext>>();
            var firstLoad = await reader.Load(draft.Lineage.Id, ct);
            var anotherLoad = await reader.Load(draft.Lineage.Id, ct);
            var first = firstLoad.ShouldBeSuccess().Lineage;
            var another = anotherLoad.ShouldBeSuccess().Lineage;
            var finalizer = new DocumentFinalizer<string>(
                Generator(draft.Source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var staged = await finalizer.FinalizeRevision(first, draft.Revision.Id, draft.Revision.Review.Revision, Context(2), ct);
            staged.ShouldBeSuccess();
            return await finalizer.FinalizeRevision(another, draft.Revision.Id, draft.Revision.Review.Revision, Context(3), ct);
        });
        var absent = await draft.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(Guid.CreateVersion7(), ct));

        // Assert
        second.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        absent.ShouldBeNull();
    }

    [Theory]
    [InlineData("release readz")]
    [InlineData("short")]
    public async Task A_body_that_no_longer_matches_the_recorded_length_and_digest_reads_as_null(string tampered)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var draft = await StoredDocumentDraft.Created(ct);
        Approve(draft.Lineage, draft.Revision);
        var finalized = await draft.Run(async provider =>
        {
            var finalizer = new DocumentFinalizer<string>(
                Generator(draft.Source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var sealedRevision = await finalizer.FinalizeRevision(draft.Lineage, draft.Revision.Id, draft.Revision.Review.Revision, Context(2), ct);
            sealedRevision.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(draft.Lineage, draft.CreatedVersion, ct);
        });
        finalized.ShouldBeSuccess();
        await draft.Run(async provider =>
        {
            var context = provider.GetRequiredService<DocumentWorkflowStorageTestContext>();
            var body = await context.Set<DocumentArtifactBodyRow>().SingleAsync(row => row.RevisionId == draft.Revision.Id, ct);
            context.Entry(body).Property(row => row.Content).CurrentValue = System.Text.Encoding.UTF8.GetBytes(tampered);
            return await context.SaveChangesAsync(ct);
        });

        // Act
        var content = await draft.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(draft.Revision.Id, ct));

        // Assert
        content.ShouldBeNull();
    }

    [Fact]
    public async Task A_body_written_for_a_revision_ID_is_read_back_once_the_host_seals_that_revision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var content = "release ready"u8.ToArray();
        await using var draft = await StoredDocumentDraft.Created(ct);
        _ = Seal(draft.Lineage, draft.Revision, content);

        // Act
        var saved = await draft.Run(async provider =>
        {
            var handle = await provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>().Write(draft.Revision.Id, content, ct);
            handle.ShouldBeSuccess().ShouldBe(draft.Revision.Id.ToString("N"));
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(draft.Lineage, draft.CreatedVersion, ct);
        });
        var read = await draft.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(draft.Revision.Id, ct));

        // Assert
        saved.ShouldBeSuccess();
        read.ShouldNotBeNull().ShouldBe(content);
    }

    [Fact]
    public async Task A_second_body_written_for_the_same_revision_ID_is_a_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var draft = await StoredDocumentDraft.Created(ct);
        _ = Seal(draft.Lineage, draft.Revision, "release ready"u8.ToArray());
        _ = await draft.Run(async provider =>
        {
            var store = provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
            var written = await store.Write(draft.Revision.Id, "release ready"u8.ToArray(), ct);
            written.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(draft.Lineage, draft.CreatedVersion, ct);
        });

        // Act
        var staged = await draft.Run(async provider =>
        {
            var store = provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
            var first = await store.Write(draft.Revision.Id, "release ready"u8.ToArray(), ct);
            var second = await store.Write(draft.Revision.Id, "release ready"u8.ToArray(), ct);
            return (first, second);
        });

        // Assert
        staged.first.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        staged.second.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
    }

    [Fact]
    public async Task A_body_for_an_empty_revision_ID_or_without_content_is_invalid_and_stages_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryDocumentArtifactScenario();

        // Act
        var results = await scenario.Run(async provider =>
        {
            var store = provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
            var noRevision = await store.Write(Guid.Empty, "release ready"u8.ToArray(), ct);
            var noContent = await store.Write(Guid.CreateVersion7(), ReadOnlyMemory<byte>.Empty, ct);
            var tracked = provider.GetRequiredService<DocumentWorkflowStorageTestContext>().ChangeTracker.Entries().Count();
            return (noRevision, noContent, tracked);
        });

        // Assert
        results.noRevision.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        results.noContent.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        results.tracked.ShouldBe(0);
    }
}
