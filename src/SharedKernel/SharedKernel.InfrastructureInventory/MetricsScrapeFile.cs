namespace SharedKernel.InfrastructureInventory;

/// <summary>A versioned native scrape or file-discovery document reviewed by the site owner.</summary>
/// <param name="Path">The file path relative to the site YAML.</param>
/// <param name="Sha256">The expected SHA-256 digest of the file bytes.</param>
public sealed record MetricsScrapeFile(string Path, string Sha256);
