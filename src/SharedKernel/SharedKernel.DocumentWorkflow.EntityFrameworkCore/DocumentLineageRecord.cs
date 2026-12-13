namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Describes a stored lineage for queries, without its revisions or their content.</summary>
public sealed record DocumentLineageRecord
{
    /// <summary>Gets the lineage identity.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the application source shared by every revision.</summary>
    public required Guid SourceId { get; init; }

    /// <summary>Gets the highest allocated revision number.</summary>
    public required int HighestRevision { get; init; }

    /// <summary>Gets the highest revision number reached by finalization history.</summary>
    public required int HighestFinalizedRevision { get; init; }

    /// <summary>Gets the revision whose artifact must be regenerated, or null.</summary>
    public required Guid? RegenerationRequiredRevisionId { get; init; }

    /// <summary>Gets the optimistic concurrency token.</summary>
    public required long Version { get; init; }
}
