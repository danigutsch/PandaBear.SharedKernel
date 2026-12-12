using SharedKernel.DispositionHold;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Builds the disposition scope that places a document lineage under a hold.</summary>
public static class DocumentLineageHoldScope
{
    /// <summary>Creates the scope of one lineage for the host-chosen scope kind.</summary>
    /// <param name="kind">The host's scope kind for document lineages, such as <c>document-lineage</c>.</param>
    /// <param name="lineageId">The lineage identity.</param>
    /// <returns>The scope whose key is the lineage identity without separators.</returns>
    /// <exception cref="ArgumentException">Thrown when the kind is not a valid scope kind.</exception>
    public static DispositionScope For(string kind, Guid lineageId) => DispositionScope.From(kind, lineageId.ToString("N"));
}
