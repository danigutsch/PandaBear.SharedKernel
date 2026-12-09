namespace SharedKernel.InfrastructureInventory;

/// <summary>The site-owned input directory and panel expectations for a metrics verification run.</summary>
/// <param name="Directory">The trusted site-relative directory of provisioned Grafana JSON files.</param>
/// <param name="DefaultWindow">Lookback for a board whose picker has no relative starting time.</param>
/// <param name="EmptyUntilPopulated">Temporarily empty targets whose exception must be removed after data appears.</param>
/// <param name="QuietWhenHealthy">Event or alarm targets for which both zero series and observed events are valid.</param>
public sealed record MetricDashboardSource(string Directory, string DefaultWindow, IReadOnlyList<MetricPanelExpectation> EmptyUntilPopulated,
    IReadOnlyList<MetricPanelExpectation> QuietWhenHealthy);
