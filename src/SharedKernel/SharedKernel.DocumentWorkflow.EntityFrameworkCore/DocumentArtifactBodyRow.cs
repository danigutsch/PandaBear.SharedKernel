namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>The sealed bytes of one revision's artifact, stored apart from the revision metadata.</summary>
internal sealed class DocumentArtifactBodyRow
{
    private DocumentArtifactBodyRow()
    {
    }

    /// <summary>Initializes a body for a revision.</summary>
    /// <param name="revisionId">The revision that the bytes belong to.</param>
    /// <param name="content">The sealed bytes; the row keeps its own copy.</param>
    public DocumentArtifactBodyRow(Guid revisionId, ReadOnlySpan<byte> content)
    {
        RevisionId = revisionId;
        Content = content.ToArray();
    }

    /// <summary>Gets the revision that the bytes belong to.</summary>
    public Guid RevisionId { get; private set; }

    /// <summary>Gets the sealed bytes.</summary>
    public byte[] Content { get; private set; } = [];
}
