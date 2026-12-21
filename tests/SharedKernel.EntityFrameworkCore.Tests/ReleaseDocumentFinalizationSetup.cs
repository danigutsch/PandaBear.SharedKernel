using System.Security.Cryptography;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Creates lineages, approvals and finalization requests for the neutral release document.</summary>
internal static class ReleaseDocumentFinalizationSetup
{
    /// <summary>Gets the operator pseudonym used by the test host.</summary>
    public const string Actor = "release-operator";

    /// <summary>Gets the correlation identifier of the finalization requests.</summary>
    public const string Correlation = "finalize-1";

    /// <summary>Gets the draft retention used by the test host.</summary>
    public static TimeSpan DraftRetention { get; } = TimeSpan.FromDays(30);

    /// <summary>Gets the fixed clock value used by the test host.</summary>
    public static DateTimeOffset RecordedAt { get; } = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the artifact policy of the test finalizer.</summary>
    public static DocumentFinalizerOptions Options { get; } = new("text/plain", ".txt", "release-renderer-1", "release-retention-1", 1024);

    /// <summary>Creates a generator for the release source.</summary>
    public static DocumentGenerator<string> Generator(ReleaseDocumentSource source) => new(source, source, DraftRetention);

    /// <summary>Creates a finalizer that stores every artifact under one handle.</summary>
    public static DocumentFinalizer<string> Finalizer(ReleaseDocumentSource source, ReleaseDocumentArtifactStore artifacts) =>
        new(Generator(source), new ReleaseDocumentRenderer(), artifacts, Options);

    /// <summary>Creates the context of an operation at the given offset from <see cref="RecordedAt"/>.</summary>
    public static DocumentOperationContext Context(int minutes = 0, string correlation = "request-1") =>
        new(Actor, correlation, RecordedAt.AddMinutes(minutes));

    /// <summary>Generates a lineage with its first draft.</summary>
    public static async ValueTask<DocumentLineage> Generate(ReleaseDocumentSource source, CancellationToken ct, Guid? lineageId = null)
    {
        var generated = await Generator(source).Generate(
            lineageId ?? Guid.CreateVersion7(), Guid.CreateVersion7(), DocumentReviewLanes.SingleReviewer, Context(), ct);
        return generated.ShouldBeSuccess();
    }

    /// <summary>Starts review and approves a revision in the single lane.</summary>
    public static void Approve(DocumentLineage lineage, DocumentRevision revision, int minutes = 1)
    {
        lineage.BeginReview(revision.Id, Context(minutes)).ShouldBeSuccess();
        lineage.Approve(revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked", revision.Origin, Context(minutes))
            .ShouldBeSuccess();
    }

    /// <summary>Approves and seals a revision with provenance of the given bytes.</summary>
    public static DocumentArtifact Seal(DocumentLineage lineage, DocumentRevision revision, byte[] content, int minutes = 1)
    {
        Approve(lineage, revision, minutes);
        var artifact = new DocumentArtifact(
            $"private/{revision.Id:N}", $"document-{revision.Id:N}-r{revision.Number}.txt", content.Length,
            Convert.ToHexStringLower(SHA256.HashData(content)), "text/plain", "release-renderer-1", "release-retention-1");
        lineage.Seal(revision.Id, revision.Review.Revision, artifact, revision.Origin, Context(minutes)).ShouldBeSuccess();
        return artifact;
    }

    /// <summary>Creates a finalization request from a committed approved lineage.</summary>
    public static DocumentFinalizationRequest ToRequest(PersistedDocumentLineage approved)
    {
        var revision = approved.Lineage.Revisions[^1];
        return new(revision.Id, approved.Version, revision.Review.Revision, Actor, Correlation, IdempotencyKey.From("private-client-token"));
    }

    /// <summary>Creates the first draft and saves the approved state through the normal store.</summary>
    public static async ValueTask<PersistedDocumentLineage> PersistApproved(
        ReleaseDocumentSource source, PostgreSqlDocumentWorkflowScenario scenario, CancellationToken ct)
    {
        var lineage = await Generate(source, ct);
        var created = await scenario.Run(async store => await store.Create(lineage, ct));
        Approve(lineage, lineage.Revisions[0]);
        var persisted = await scenario.Run(async store => await store.Save(lineage, created.ShouldBeSuccess().Version, ct));
        return persisted.ShouldBeSuccess();
    }

    /// <summary>Creates a lineage and saves its first revision sealed with a fixed artifact.</summary>
    public static async ValueTask<long> PersistSealed(PostgreSqlDocumentWorkflowScenario database, DocumentLineage lineage, CancellationToken ct)
    {
        var created = await database.Run(async store => await store.Create(lineage, ct));
        _ = Seal(lineage, lineage.Revisions[0], "release ready"u8.ToArray());
        var saved = await database.Run(async store => await store.Save(lineage, created.ShouldBeSuccess().Version, ct));
        return saved.ShouldBeSuccess().Version;
    }
}
