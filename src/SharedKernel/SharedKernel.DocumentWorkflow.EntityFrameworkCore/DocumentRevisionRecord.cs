namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Describes a stored revision for queries: its lifecycle and provenance, without content, review evidence or artifact handle.</summary>
public sealed record DocumentRevisionRecord
{
    /// <summary>Gets the revision identity.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the owning lineage.</summary>
    public required Guid LineageId { get; init; }

    /// <summary>Gets the revision number within the lineage.</summary>
    public required int Number { get; init; }

    /// <summary>Gets the revision this one replaced, or null.</summary>
    public required Guid? ReplacesRevisionId { get; init; }

    /// <summary>Gets the lifecycle phase.</summary>
    public required DocumentLifecycleStatus Status { get; init; }

    /// <summary>Gets when the revision was generated.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets when the revision last changed.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Gets when the unfinalized revision becomes eligible for purge, or null once it is finalized.</summary>
    public required DateTimeOffset? RetentionExpiresAt { get; init; }

    /// <summary>Gets when the revision was finalized, or null.</summary>
    public required DateTimeOffset? FinalizedAt { get; init; }

    /// <summary>Gets the safe name of the finalized artifact, or null.</summary>
    public required string? ArtifactName { get; init; }

    /// <summary>Gets the byte length of the finalized artifact, or null.</summary>
    public required int? ArtifactLength { get; init; }

    /// <summary>Gets the lowercase hexadecimal SHA-256 digest of the finalized artifact, or null.</summary>
    public required string? ArtifactSha256 { get; init; }
}
