namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A host row that belongs to a stored lineage and one of its revisions.</summary>
internal sealed class DocumentShelfMark
{
    /// <summary>Gets the revision and key of the row.</summary>
    public required Guid RevisionId { get; init; }

    /// <summary>Gets the lineage of the revision.</summary>
    public required Guid LineageId { get; init; }
}
