using System.Security.Cryptography;

namespace SharedKernel.DocumentWorkflow.Tests.Unit;

/// <summary>Builds lineages and contexts for the release-note consumer.</summary>
internal static class DocumentWorkflowTestHost
{
    /// <summary>Gets the draft retention used by the tests.</summary>
    public static TimeSpan DraftRetention { get; } = TimeSpan.FromDays(30);

    /// <summary>Gets the fixed time of the first operation.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the artifact policy used by the tests.</summary>
    public static DocumentFinalizerOptions FinalizerOptions(int maximumArtifactBytes = 16_384) =>
        new("text/html", ".html", "html-renderer-1", "retention-policy-1", maximumArtifactBytes);

    /// <summary>Creates the context of an operation by the given actor at the given offset from <see cref="Now"/>.</summary>
    public static DocumentOperationContext Context(string actor = "staff-1", int minutes = 0) =>
        new(actor, $"request-{minutes}", Now.AddMinutes(minutes));

    /// <summary>Creates a generator for the consumer.</summary>
    public static DocumentGenerator<string> Generator(ReleaseNoteConsumer consumer) => new(consumer, consumer, DraftRetention);

    /// <summary>Creates a finalizer for the consumer.</summary>
    public static DocumentFinalizer<string> Finalizer(ReleaseNoteConsumer consumer, int maximumArtifactBytes = 16_384) =>
        new(Generator(consumer), new HtmlDocumentRenderer(), consumer, FinalizerOptions(maximumArtifactBytes));

    /// <summary>Generates a lineage reviewed by a single reviewer.</summary>
    public static async ValueTask<DocumentLineage> Generate(ReleaseNoteConsumer consumer, CancellationToken ct, IEnumerable<string>? lanes = null)
    {
        var generated = await Generator(consumer).Generate(
            Guid.CreateVersion7(), Guid.CreateVersion7(), lanes ?? DocumentReviewLanes.SingleReviewer, Context(), ct);
        return generated.ShouldBeSuccess();
    }

    /// <summary>Starts review of a revision and approves it in the single lane with fresh provenance.</summary>
    public static DocumentRevision Approve(DocumentLineage lineage, DocumentRevision revision, int minutes = 1)
    {
        lineage.BeginReview(revision.Id, Context(minutes: minutes)).ShouldBeSuccess();
        lineage.Approve(revision.Id, revision.Review.Revision, DocumentReviewLanes.Approval, "checked", revision.Origin, Context(minutes: minutes))
            .ShouldBeSuccess();
        return revision;
    }

    /// <summary>Creates complete artifact provenance for content sealed outside the finalizer.</summary>
    public static DocumentArtifact Artifact(string reference, byte[] content) => new(
        reference, "document-test.html", content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), "text/html",
        "html-renderer-1", "retention-policy-1");

    /// <summary>Approves and seals the revision with a fixed artifact.</summary>
    public static DocumentRevision ApproveAndSeal(DocumentLineage lineage, DocumentRevision revision, string reference, int minutes = 1)
    {
        Approve(lineage, revision, minutes);
        lineage.Seal(revision.Id, revision.Review.Revision, Artifact(reference, [1, 2, 3]), revision.Origin, Context(minutes: minutes))
            .ShouldBeSuccess();
        return revision;
    }

    /// <summary>Builds a lineage with a superseded, a voided, and an edited in-review revision.</summary>
    public static async ValueTask<DocumentLineage> RetiredLineage(ReleaseNoteConsumer consumer, CancellationToken ct)
    {
        var lineage = await Generate(consumer, ct);
        var first = ApproveAndSeal(lineage, lineage.Revisions[0], "private/release-1");
        var second = lineage.Regenerate(first.Id, first.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 2))
            .ShouldBeSuccess();
        ApproveAndSeal(lineage, second, "private/release-2", minutes: 3);
        lineage.Void(second.Id, "administrative", Context(minutes: 4)).ShouldBeSuccess();
        var third = lineage.Regenerate(second.Id, second.Origin, consumer.Create("19"), DraftRetention, Context(minutes: 5))
            .ShouldBeSuccess();
        lineage.BeginReview(third.Id, Context(minutes: 6)).ShouldBeSuccess();
        lineage.EditField(third.Id, "summary", "Edited", Context(minutes: 6)).ShouldBeSuccess();
        return lineage;
    }
}
