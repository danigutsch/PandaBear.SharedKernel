namespace SharedKernel.InfrastructureInventory;

/// <summary>Resolves an environment substitution in the site's native scrape configuration.</summary>
/// <param name="Variable">The variable name used in the configuration.</param>
/// <param name="Password">The Aspire parameter and SOPS selector supplying its value.</param>
public sealed record MetricsScrapeCredential(string Variable, ServicePassword Password);
