namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Stores a lineage, its finalization history and its optimistic concurrency token.</summary>
internal sealed class DocumentLineageRow
{
    private DocumentLineageRow()
    {
    }

    /// <summary>Creates the row of a new lineage.</summary>
    public DocumentLineageRow(DocumentLineage lineage)
    {
        Id = lineage.Id;
        SourceId = lineage.SourceId;
        Write(lineage);
    }

    /// <summary>Gets the lineage identity.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the application source shared by every revision.</summary>
    public Guid SourceId { get; private set; }

    /// <summary>Gets the highest allocated revision number.</summary>
    public int HighestRevision { get; private set; }

    /// <summary>Gets the highest revision number reached by finalization history.</summary>
    public int HighestFinalizedRevision { get; private set; }

    /// <summary>Gets the revision whose artifact must be regenerated, or null.</summary>
    public Guid? RegenerationRequiredRevisionId { get; private set; }

    /// <summary>Gets the optimistic concurrency token.</summary>
    public long Version { get; private set; }

    /// <summary>Gets the stored revisions.</summary>
    public List<DocumentRevisionRow> Revisions { get; private set; } = [];

    /// <summary>Copies the lineage state, adds new revision rows and advances the concurrency token.</summary>
    /// <exception cref="OverflowException">Thrown when the concurrency token cannot advance.</exception>
    public void Write(DocumentLineage lineage)
    {
        HighestRevision = lineage.HighestRevision;
        HighestFinalizedRevision = lineage.HighestFinalizedRevision;
        RegenerationRequiredRevisionId = lineage.RegenerationRequiredRevisionId;
        foreach (var revision in lineage.Revisions)
        {
            var snapshot = revision.Snapshot();
            var row = Revisions.Find(candidate => candidate.Id == snapshot.Id);
            if (row is null)
            {
                Revisions.Add(new DocumentRevisionRow(snapshot));
            }
            else
            {
                row.Write(snapshot);
            }
        }

        Touch();
    }

    /// <summary>Advances the concurrency token after a change of the lineage or its revisions.</summary>
    /// <exception cref="OverflowException">Thrown when the concurrency token cannot advance.</exception>
    public void Touch() => Version = checked(Version + 1);

    /// <summary>Reconstructs the snapshot of the stored lineage, or null when a stored payload is unreadable.</summary>
    public DocumentLineageSnapshot? ToSnapshot()
    {
        var revisions = new List<DocumentRevisionSnapshot>(Revisions.Count);
        foreach (var row in Revisions)
        {
            var revision = row.ToSnapshot(SourceId);
            if (revision is null)
            {
                return null;
            }

            revisions.Add(revision);
        }

        return new DocumentLineageSnapshot(Id, SourceId, HighestRevision, HighestFinalizedRevision, RegenerationRequiredRevisionId, [.. revisions]);
    }
}
