using System.Security.Cryptography;
using System.Text;
using static SharedKernel.DocumentWorkflow.Tests.Unit.DocumentWorkflowTestHost;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Verifies artifact rendering, storage, and provenance using the release-note consumer.</summary>
public sealed class DocumentFinalizerTests
{
    [Fact]
    public async Task Approved_finalization_is_repeatable_and_records_the_exact_renderer_output_provenance()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);
        var bytes = new HtmlDocumentRenderer().Render(revision.Content.ToRenderRequest());
        var finalizer = Finalizer(consumer);

        // Act
        var first = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(minutes: 2), ct);
        var retried = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(minutes: 3), ct);

        // Assert
        first.ShouldBeSuccess().ShouldBeSameAs(revision);
        retried.ShouldBeSuccess().ShouldBeSameAs(revision);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Finalized);
        revision.FinalizedAt.ShouldBe(Now.AddMinutes(2));
        var artifact = revision.Artifact.ShouldNotBeNull();
        artifact.Name.ShouldBe($"document-{revision.Id:N}-r1.html");
        artifact.Length.ShouldBe(bytes.Length);
        artifact.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(bytes)));
        artifact.MediaType.ShouldBe("text/html");
        artifact.RendererVersion.ShouldBe("html-renderer-1");
        artifact.RetentionPolicyId.ShouldBe("retention-policy-1");
        artifact.ToString().ShouldNotContain(artifact.Reference, StringComparison.Ordinal);
        consumer.ArtifactCount.ShouldBe(1);
        consumer.StoredArtifactName.ShouldBe(artifact.Name);
        consumer.ReadArtifact(artifact.Reference).ShouldBe(Encoding.UTF8.GetString(bytes));
        lineage.PendingAuditEntries.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);
    }

    [Fact]
    public async Task Unapproved_stale_and_oversized_artifacts_are_rejected_before_storage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = lineage.Revisions[0];
        lineage.BeginReview(revision.Id, Context()).ShouldBeSuccess();
        var finalizer = Finalizer(consumer);

        // Act
        var unapproved = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);
        lineage.Approve(revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked", revision.Origin, Context())
            .ShouldBeSuccess();
        var oversized = await Finalizer(consumer, maximumArtifactBytes: 1)
            .FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);
        var missing = await finalizer.FinalizeRevision(lineage, Guid.CreateVersion7(), revision.Review.Revision, Context(), ct);
        consumer.SourceVersion = "build-2";
        var stale = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);

        // Assert
        unapproved.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        oversized.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
        missing.ShouldBeFailure(ResultStatus.NotFound, ResultErrorCodes.NotFound);
        stale.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        consumer.ArtifactCount.ShouldBe(0);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
    }

    [Fact]
    public async Task Source_change_during_storage_keeps_the_revision_unsealed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer { ChangeSourceAfterArtifactWrite = true };
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);

        // Act
        var result = await Finalizer(consumer).FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);

        // Assert
        result.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        revision.Artifact.ShouldBeNull();
        lineage.HighestFinalizedRevision.ShouldBe(0);
    }

    [Fact]
    public async Task Storage_failure_leaves_the_revision_approved_and_a_retry_stores_the_same_artifact()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer { ArtifactStoreUnavailable = true };
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);
        var finalizer = Finalizer(consumer);

        // Act
        var failed = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);
        var statusAfterFailure = revision.Status;
        consumer.ArtifactStoreUnavailable = false;
        var retried = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);

        // Assert
        failed.ShouldBeFailure(ResultStatus.Unavailable, ResultErrorCodes.Unavailable);
        statusAfterFailure.ShouldBe(DocumentLifecycleStatus.Approved);
        retried.ShouldBeSuccess();
        consumer.ArtifactCount.ShouldBe(1);
    }

    [Fact]
    public async Task An_unavailable_source_fails_finalization_before_and_after_storage()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var consumer = new ReleaseNoteConsumer();
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);
        var finalizer = Finalizer(consumer);

        // Act
        consumer.SourceUnavailable = true;
        var beforeStorage = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);
        var storedBefore = consumer.ArtifactCount;
        consumer.SourceUnavailable = false;
        consumer.LoseSourceAfterArtifactWrite = true;
        var afterStorage = await finalizer.FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);

        // Assert
        beforeStorage.ShouldBeFailure(ResultStatus.Unavailable, ResultErrorCodes.Unavailable);
        storedBefore.ShouldBe(0);
        afterStorage.ShouldBeFailure(ResultStatus.Unavailable, ResultErrorCodes.Unavailable);
        consumer.ArtifactCount.ShouldBe(1);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        revision.Artifact.ShouldBeNull();
        lineage.HighestFinalizedRevision.ShouldBe(0);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("oversized")]
    public async Task An_unusable_store_handle_leaves_the_revision_approved(string returned)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var handle = returned == "oversized" ? new string('h', DocumentArtifact.MaximumReferenceLength + 1) : returned;
        var consumer = new ReleaseNoteConsumer { ReturnedHandle = handle };
        var lineage = await Generate(consumer, ct);
        var revision = Approve(lineage, lineage.Revisions[0]);

        // Act
        var result = await Finalizer(consumer).FinalizeRevision(lineage, revision.Id, revision.Review.Revision, Context(), ct);

        // Assert
        result.ShouldBeFailure(ResultStatus.Error, ResultErrorCodes.Error);
        revision.Status.ShouldBe(DocumentLifecycleStatus.Approved);
        revision.Artifact.ShouldBeNull();
        lineage.PendingAuditEntries.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);
    }

    [Fact]
    public void Options_reject_unsafe_extensions_and_blank_provenance()
    {
        // Arrange
        Func<DocumentFinalizerOptions> traversal = () => new("text/html", "/../x", "renderer-1", "policy-1", 10);
        Func<DocumentFinalizerOptions> blankRenderer = () => new("text/html", ".html", " ", "policy-1", 10);
        Func<DocumentFinalizerOptions> blankPolicy = () => new("text/html", ".html", "renderer-1", "", 10);
        Func<DocumentFinalizerOptions> noLimit = () => new("text/html", ".html", "renderer-1", "policy-1", 0);

        // Act
        var options = FinalizerOptions();

        // Assert
        traversal.ShouldThrow<ArgumentException>();
        blankRenderer.ShouldThrow<ArgumentException>();
        blankPolicy.ShouldThrow<ArgumentException>();
        noLimit.ShouldThrow<ArgumentOutOfRangeException>();
        options.FileExtension.ShouldBe(".html");
    }
}
