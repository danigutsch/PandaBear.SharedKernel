using SharedKernel.DocumentWorkflow;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A lineage and the version the store assigned when it created it.</summary>
/// <param name="Lineage">The lineage, which the caller changes and saves.</param>
/// <param name="Version">The version the store assigned when it created the lineage.</param>
internal sealed record StoredLineage(DocumentLineage Lineage, long Version);
