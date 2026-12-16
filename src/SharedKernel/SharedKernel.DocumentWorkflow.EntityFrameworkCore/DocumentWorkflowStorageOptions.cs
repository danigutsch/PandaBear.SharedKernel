namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Chooses whether and where the workflow maps the table that holds sealed artifact bodies.</summary>
/// <remarks>
/// A host that already owns a body table sets <see cref="MapArtifactBodies"/> to <see langword="false"/> and registers its own
/// <see cref="IDocumentArtifactStore"/>, or keeps the workflow's table and renames it here.
/// </remarks>
public sealed class DocumentWorkflowStorageOptions
{
    /// <summary>The longest name PostgreSQL keeps without truncation.</summary>
    internal const int MaximumIdentifierLength = 63;

    /// <summary>Gets or sets whether the model maps the body table and the storage registers the artifact store and reader. The default is <see langword="true"/>.</summary>
    public bool MapArtifactBodies { get; set; } = true;

    /// <summary>Gets or sets the schema of the body table. The default is <see cref="DocumentWorkflowSchema.Schema"/>.</summary>
    public string ArtifactBodiesSchema { get; set; } = DocumentWorkflowSchema.Schema;

    /// <summary>Gets or sets the name of the body table. The default is <see cref="DocumentWorkflowSchema.ArtifactBodiesTable"/>.</summary>
    public string ArtifactBodiesTable { get; set; } = DocumentWorkflowSchema.ArtifactBodiesTable;

    /// <summary>Returns a copy that the registration keeps, so later changes to this instance do not alter the model.</summary>
    /// <returns>The validated copy.</returns>
    /// <exception cref="ArgumentException">Thrown when a mapped body table has a blank or over-long schema or table name.</exception>
    internal DocumentWorkflowStorageOptions Freeze()
    {
        if (MapArtifactBodies)
        {
            ValidateName(ArtifactBodiesSchema, nameof(ArtifactBodiesSchema));
            ValidateName(ArtifactBodiesTable, nameof(ArtifactBodiesTable));
        }

        return new DocumentWorkflowStorageOptions
        {
            MapArtifactBodies = MapArtifactBodies,
            ArtifactBodiesSchema = ArtifactBodiesSchema,
            ArtifactBodiesTable = ArtifactBodiesTable,
        };
    }

    private static void ValidateName(string name, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaximumIdentifierLength)
        {
            throw new ArgumentException(
                $"The {parameterName} must be a non-blank name of at most {MaximumIdentifierLength} characters.", parameterName);
        }
    }
}
