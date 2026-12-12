namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Pairs a restored lineage with the concurrency token observed when it was loaded or saved.</summary>
/// <param name="Lineage">The validated lineage.</param>
/// <param name="Version">The optimistic concurrency token to pass to the next save.</param>
public sealed record PersistedDocumentLineage(DocumentLineage Lineage, long Version);
