using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests that the EF artifact store keeps sealed bytes with their revision and that the reader verifies them.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.DocumentWorkflowCapability)]
public sealed class DocumentArtifactStoreTests
{
    [Fact]
    public async Task A_finalized_artifact_is_stored_with_its_revision_and_read_back_verified()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var source = new ReleaseDocumentSource();
        await using var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(source, ct);
        var revision = lineage.Revisions[0];
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        var createdVersion = created.ShouldBeSuccess().Version;
        Approve(lineage, revision);

        // Act
        var finalized = await scenario.Run(async provider =>
        {
            var finalizer = new DocumentFinalizer<string>(
                Generator(source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var sealedRevision = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(2), ct);
            sealedRevision.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>()
                .Save(lineage, createdVersion, ct);
        });
        var content = await scenario.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(revision.Id, ct));

        // Assert
        finalized.ShouldBeSuccess();
        lineage.GetRevision(revision.Id).ShouldNotBeNull().Artifact.ShouldNotBeNull().Reference.ShouldBe(revision.Id.ToString("N"));
        content.ShouldNotBeNull().ShouldBe("release ready"u8.ToArray());
    }

    [Fact]
    public async Task A_second_write_for_the_same_revision_is_a_conflict_and_a_missing_body_reads_as_null()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var source = new ReleaseDocumentSource();
        await using var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(source, ct);
        var revision = lineage.Revisions[0];
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        var createdVersion = created.ShouldBeSuccess().Version;
        Approve(lineage, revision);
        var approved = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>()
            .Save(lineage, createdVersion, ct));
        approved.ShouldBeSuccess();

        // Act
        var second = await scenario.Run(async provider =>
        {
            var reader = provider.GetRequiredService<DocumentWorkflowReader<DocumentWorkflowStorageTestContext>>();
            var firstLoad = await reader.Load(lineage.Id, ct);
            var anotherLoad = await reader.Load(lineage.Id, ct);
            var first = firstLoad.ShouldBeSuccess().Lineage;
            var another = anotherLoad.ShouldBeSuccess().Lineage;
            var finalizer = new DocumentFinalizer<string>(
                Generator(source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var staged = await finalizer.FinalizeRevision(first, revision.Id, revision.Review.Revision, Context(2), ct);
            staged.ShouldBeSuccess();
            return await finalizer.FinalizeRevision(another, revision.Id, revision.Review.Revision, Context(3), ct);
        });
        var absent = await scenario.Run(async provider =>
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
        var source = new ReleaseDocumentSource();
        await using var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(source, ct);
        var revision = lineage.Revisions[0];
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        var createdVersion = created.ShouldBeSuccess().Version;
        Approve(lineage, revision);
        var finalized = await scenario.Run(async provider =>
        {
            var finalizer = new DocumentFinalizer<string>(
                Generator(source), new ReleaseDocumentRenderer(), provider.GetRequiredService<IDocumentArtifactStore>(), Options);
            var sealedRevision = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(2), ct);
            sealedRevision.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(lineage, createdVersion, ct);
        });
        finalized.ShouldBeSuccess();
        await scenario.Run(async provider =>
        {
            var context = provider.GetRequiredService<DocumentWorkflowStorageTestContext>();
            var body = await context.Set<DocumentArtifactBodyRow>().SingleAsync(row => row.RevisionId == revision.Id, ct);
            context.Entry(body).Property(row => row.Content).CurrentValue = System.Text.Encoding.UTF8.GetBytes(tampered);
            return await context.SaveChangesAsync(ct);
        });

        // Act
        var content = await scenario.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(revision.Id, ct));

        // Assert
        content.ShouldBeNull();
    }

    [Fact]
    public async Task A_body_written_for_a_revision_ID_is_read_back_once_the_host_seals_that_revision()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var content = "release ready"u8.ToArray();
        await using var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var revision = lineage.Revisions[0];
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        var createdVersion = created.ShouldBeSuccess().Version;
        _ = Seal(lineage, revision, content);

        // Act
        var saved = await scenario.Run(async provider =>
        {
            var handle = await provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>().Write(revision.Id, content, ct);
            handle.ShouldBeSuccess().ShouldBe(revision.Id.ToString("N"));
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(lineage, createdVersion, ct);
        });
        var read = await scenario.Run(async provider =>
            await provider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowStorageTestContext>>().ReadFinalized(revision.Id, ct));

        // Assert
        saved.ShouldBeSuccess();
        read.ShouldNotBeNull().ShouldBe(content);
    }

    [Fact]
    public async Task A_second_body_written_for_the_same_revision_ID_is_a_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(new ReleaseDocumentSource(), ct);
        var revision = lineage.Revisions[0];
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        var createdVersion = created.ShouldBeSuccess().Version;
        _ = Seal(lineage, revision, "release ready"u8.ToArray());
        await scenario.Run(async provider =>
        {
            var store = provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
            var written = await store.Write(revision.Id, "release ready"u8.ToArray(), ct);
            written.ShouldBeSuccess();
            return await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Save(lineage, createdVersion, ct);
        });

        // Act
        var staged = await scenario.Run(async provider =>
        {
            var store = provider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowStorageTestContext>>();
            var first = await store.Write(revision.Id, "release ready"u8.ToArray(), ct);
            var second = await store.Write(revision.Id, "release ready"u8.ToArray(), ct);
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
