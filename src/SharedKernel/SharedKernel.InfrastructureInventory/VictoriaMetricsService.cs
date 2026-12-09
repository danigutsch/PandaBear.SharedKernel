using SharedKernel.VictoriaMetrics;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Places a single-node VictoriaMetrics time series database on a site host.</summary>
/// <param name="Id">The resource identifier.</param>
/// <param name="Host">The selected site host.</param>
/// <param name="StorageRoot">The persistent metrics directory.</param>
/// <param name="RetentionDays">The number of days to retain samples.</param>
public sealed record VictoriaMetricsService(string Id, string Host, string StorageRoot, int RetentionDays)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => Scrape?.Credentials.Select(binding => binding.Password).ToArray() ?? [];

    /// <summary>Gets the optional checked scrape configuration and discovery files.</summary>
    public MetricsScrapeConfiguration? Scrape { get; init; }

    /// <summary>Gets the site-owned MetricsQL selectors keyed by observation name.</summary>
    public IReadOnlyDictionary<string, string> Observations { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the optional site policy for assessing the freshness and health of required observations.</summary>
    public MetricAssessmentPolicy? Assessment { get; init; }

    /// <summary>Gets the native alert rules and liveness expression used for operator inspection.</summary>
    public MetricRuleSource? Rules { get; init; }

    /// <summary>Gets the site-defined archive producers and their independent native evidence.</summary>
    public IReadOnlyList<ArchiveMetricSource> ArchiveChecks { get; init; } = [];

    /// <summary>Gets the optional file-provisioned dashboards whose queries are verified against this store.</summary>
    public MetricDashboardSource? Dashboards { get; init; }

    /// <summary>Gets the optional host listener. Without a listener the service is available within the Compose network.</summary>
    public ServiceHttpEndpoint? Http { get; init; }
}
