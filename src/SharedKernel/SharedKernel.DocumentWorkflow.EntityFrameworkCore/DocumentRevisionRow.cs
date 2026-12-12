using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Stores one revision: lifecycle and provenance as columns, content and review evidence as a versioned payload.</summary>
internal sealed class DocumentRevisionRow
{
    private const int CurrentPayloadVersion = 2;

    private DocumentRevisionRow()
    {
    }

    /// <summary>Creates the row of a new revision.</summary>
    public DocumentRevisionRow(DocumentRevisionSnapshot revision)
    {
        Id = revision.Id;
        LineageId = revision.LineageId;
        Number = revision.Number;
        ReplacesRevisionId = revision.ReplacesRevisionId;
        SourceVersion = revision.Origin.SourceVersion;
        TemplateId = revision.Origin.TemplateId;
        TemplateVersion = revision.Origin.TemplateVersion;
        CreatedAt = revision.CreatedAt;
        Write(revision);
    }

    /// <summary>Gets the revision identity.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the owning lineage.</summary>
    public Guid LineageId { get; private set; }

    /// <summary>Gets the revision number within the lineage.</summary>
    public int Number { get; private set; }

    /// <summary>Gets the revision this one replaced.</summary>
    public Guid? ReplacesRevisionId { get; private set; }

    /// <summary>Gets the lifecycle phase.</summary>
    public DocumentLifecycleStatus Status { get; private set; }

    /// <summary>Gets the captured source version.</summary>
    public string SourceVersion { get; private set; } = string.Empty;

    /// <summary>Gets the template identity.</summary>
    public string TemplateId { get; private set; } = string.Empty;

    /// <summary>Gets the template version.</summary>
    public string TemplateVersion { get; private set; } = string.Empty;

    /// <summary>Gets when the revision was generated.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets when the revision last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Gets when the unfinalized revision becomes eligible for purge.</summary>
    public DateTimeOffset? RetentionExpiresAt { get; private set; }

    /// <summary>Gets when the revision was finalized.</summary>
    public DateTimeOffset? FinalizedAt { get; private set; }

    /// <summary>Gets the private artifact handle.</summary>
    public string? ArtifactReference { get; private set; }

    /// <summary>Gets the safe artifact name.</summary>
    public string? ArtifactName { get; private set; }

    /// <summary>Gets the artifact length in bytes.</summary>
    public int? ArtifactLength { get; private set; }

    /// <summary>Gets the lowercase hexadecimal SHA-256 digest of the artifact.</summary>
    public string? ArtifactSha256 { get; private set; }

    /// <summary>Gets the artifact media type.</summary>
    public string? ArtifactMediaType { get; private set; }

    /// <summary>Gets the renderer version that produced the artifact.</summary>
    public string? ArtifactRendererVersion { get; private set; }

    /// <summary>Gets the retention policy recorded with the artifact.</summary>
    public string? ArtifactRetentionPolicyId { get; private set; }

    /// <summary>Gets the host-defined void reason.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>Gets the schema version of the payload.</summary>
    public int PayloadVersion { get; private set; }

    /// <summary>Gets the serialized content and review evidence.</summary>
    public string Payload { get; private set; } = string.Empty;

    /// <summary>Copies the mutable state of the revision.</summary>
    public void Write(DocumentRevisionSnapshot revision)
    {
        Status = revision.Status;
        UpdatedAt = revision.UpdatedAt;
        RetentionExpiresAt = revision.RetentionExpiresAt;
        FinalizedAt = revision.FinalizedAt;
        ArtifactReference = revision.Artifact?.Reference;
        ArtifactName = revision.Artifact?.Name;
        ArtifactLength = revision.Artifact?.Length;
        ArtifactSha256 = revision.Artifact?.Sha256;
        ArtifactMediaType = revision.Artifact?.MediaType;
        ArtifactRendererVersion = revision.Artifact?.RendererVersion;
        ArtifactRetentionPolicyId = revision.Artifact?.RetentionPolicyId;
        VoidReason = revision.VoidReason;
        Payload = JsonSerializer.Serialize(DocumentRevisionPayload.From(revision), DocumentRevisionPayloadJsonContext.Default.DocumentRevisionPayload);
        PayloadVersion = CurrentPayloadVersion;
    }

    /// <summary>Reconstructs the revision snapshot, or null for an unsupported or unreadable payload.</summary>
    public DocumentRevisionSnapshot? ToSnapshot(Guid sourceId)
    {
        if (PayloadVersion != CurrentPayloadVersion)
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Deserialize(Payload, DocumentRevisionPayloadJsonContext.Default.DocumentRevisionPayload);
            return payload is null
                ? null
                : new DocumentRevisionSnapshot(
                    Id, LineageId, Number, ReplacesRevisionId, new DocumentOrigin(sourceId, SourceVersion, TemplateId, TemplateVersion),
                    payload.ToContent(), payload.Review, Status, CreatedAt, UpdatedAt, RetentionExpiresAt, FinalizedAt, ToArtifact(),
                    VoidReason);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Creates the result for stored state that cannot be restored.</summary>
    public static Result<T> InvalidState<T>()
        where T : notnull =>
        Result.Invalid<T>("Stored document state is invalid.", "payload", "The stored document version and contents must be supported.");

    private DocumentArtifact? ToArtifact() =>
        ArtifactReference is null && ArtifactName is null && ArtifactLength is null && ArtifactSha256 is null &&
        ArtifactMediaType is null && ArtifactRendererVersion is null && ArtifactRetentionPolicyId is null
            ? null
            : new DocumentArtifact(
                ArtifactReference ?? string.Empty, ArtifactName ?? string.Empty, ArtifactLength ?? 0, ArtifactSha256 ?? string.Empty,
                ArtifactMediaType ?? string.Empty, ArtifactRendererVersion ?? string.Empty, ArtifactRetentionPolicyId ?? string.Empty);
}
