using System.Collections.Immutable;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Supplies the typed state that a host persists for a document lineage and its revisions.</summary>
/// <param name="Id">The lineage identity.</param>
/// <param name="SourceId">The application source shared by every revision.</param>
/// <param name="HighestRevision">The highest revision number ever allocated.</param>
/// <param name="HighestFinalizedRevision">The highest revision number that finalization history has reached.</param>
/// <param name="RegenerationRequiredRevisionId">The revision whose loss requires regeneration, or null.</param>
/// <param name="Revisions">The stored revisions.</param>
public sealed record DocumentLineageSnapshot(
    Guid Id,
    Guid SourceId,
    int HighestRevision,
    int HighestFinalizedRevision,
    Guid? RegenerationRequiredRevisionId,
    ImmutableArray<DocumentRevisionSnapshot> Revisions)
{
    /// <summary>Returns a diagnostic representation without private content.</summary>
    /// <returns>The redacted representation.</returns>
    public override string ToString() => $"{nameof(DocumentLineageSnapshot)} [redacted]";
}
