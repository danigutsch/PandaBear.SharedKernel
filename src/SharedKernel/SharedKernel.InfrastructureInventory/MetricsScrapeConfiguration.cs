namespace SharedKernel.InfrastructureInventory;

/// <summary>The native Prometheus scrape configuration and its file discovery inputs.</summary>
/// <param name="Config">The reviewed scrape configuration file.</param>
/// <param name="Targets">The reviewed files visible in the discovery directory.</param>
/// <param name="Credentials">The site-owned credentials referenced by the scrape configuration.</param>
public sealed record MetricsScrapeConfiguration(MetricsScrapeFile Config, IReadOnlyList<MetricsScrapeFile> Targets, IReadOnlyList<MetricsScrapeCredential> Credentials);
