namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Names the relational schema of the document workflow tables for migrations, reports and integrity checks.</summary>
/// <remarks>
/// Finalized revisions keep their artifact provenance in relational columns, so a host can reconcile stored bodies, for
/// example by passing <see cref="Schema"/>, <see cref="RevisionsTable"/>, <see cref="RevisionIdColumn"/>,
/// <see cref="FinalizedAtColumn"/>, <see cref="ArtifactLengthColumn"/> and <see cref="ArtifactSha256Column"/> to a
/// PostgreSQL artifact integrity mapping.
/// </remarks>
public static class DocumentWorkflowSchema
{
    /// <summary>The database schema of the workflow tables.</summary>
    public const string Schema = "document_workflow";

    /// <summary>The table of document lineages and their concurrency token.</summary>
    public const string LineagesTable = "lineages";

    /// <summary>The table of revisions with their lifecycle state and artifact provenance.</summary>
    public const string RevisionsTable = "revisions";

    /// <summary>The revision identity column, a UUID.</summary>
    public const string RevisionIdColumn = "Id";

    /// <summary>The nullable finalization time, set once a revision is finalized.</summary>
    public const string FinalizedAtColumn = "FinalizedAt";

    /// <summary>The nullable time at which an unfinalized revision becomes eligible for purge.</summary>
    public const string RetentionExpiresAtColumn = "RetentionExpiresAt";

    /// <summary>The recorded artifact length in bytes.</summary>
    public const string ArtifactLengthColumn = "ArtifactLength";

    /// <summary>The recorded artifact SHA-256 digest as lowercase hexadecimal.</summary>
    public const string ArtifactSha256Column = "ArtifactSha256";

    /// <summary>The table that holds the sealed artifact bytes of finalized revisions.</summary>
    public const string ArtifactBodiesTable = "artifact_bodies";

    /// <summary>
    /// The unique rule of the key of the body table: a second body for a revision violates it. A save through the workflow store or
    /// the finalization handler reports it as a concurrency conflict; a host that saves the context itself sees it as the rule of a
    /// unique constraint violation.
    /// </summary>
    public const string ArtifactBodyRule = "document-workflow.artifact-body";

    /// <summary>The column of the body table that names the revision; it is also the key of the table.</summary>
    public const string ArtifactBodyRevisionIdColumn = "RevisionId";

    /// <summary>The column of the body table that holds the sealed bytes.</summary>
    public const string ArtifactBodyContentColumn = "Content";

    /// <summary>The stored generated column of the revisions table that is true for a finalized revision and null otherwise.</summary>
    public const string ActiveFinalizedColumn = "ActiveFinalized";

    /// <summary>The name of the deferrable unique constraint that allows one finalized revision for each lineage.</summary>
    public const string ActiveFinalizedConstraint = "UQ_revisions_ActiveFinalizedLineage";
}
