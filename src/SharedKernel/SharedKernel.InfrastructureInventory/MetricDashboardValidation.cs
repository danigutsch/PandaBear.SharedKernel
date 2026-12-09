using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates the provisioned dashboard inputs and site-specific exceptions.</summary>
internal static class MetricDashboardValidation
{
    /// <summary>Requires a reviewed scrape source and an unambiguous expectation for each panel target.</summary>
    internal static void Validate(VictoriaMetricsService service, string field, ValidationErrors errors)
    {
        if (service.Dashboards is not { } source)
        {
            return;
        }

        if (service.Scrape is null || !RepositoryPath.IsValid(source.Directory) || source.Directory.Any(char.IsControl)
            || !GrafanaMetricDashboard.IsWindow(source.DefaultWindow))
        {
            errors.Add(field, "Declare a reviewed scrape configuration, a relative dashboard directory and a positive default window.");
        }

        HashSet<(string, string, string)> seen = [];
        foreach (var panel in source.EmptyUntilPopulated.Concat(source.QuietWhenHealthy))
        {
            if (!RepositoryPath.IsValid(panel.Board) || panel.Board.Contains('/', StringComparison.Ordinal)
                || !panel.Board.EndsWith(".json", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(panel.Title)
                || string.IsNullOrWhiteSpace(panel.Expression) || string.IsNullOrWhiteSpace(panel.Reason)
                || !seen.Add((panel.Board, panel.Title, panel.Expression)))
            {
                errors.Add(field, "Supply distinct dashboard filename, panel title and expression keys with a reason for accepting an empty result.");
            }
        }
    }
}
