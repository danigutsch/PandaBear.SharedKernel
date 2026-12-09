using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the site's provisioned dashboard directory and the exceptions owned by its panels.</summary>
internal static class DashboardSchema
{
    /// <summary>Extracts the optional dashboard source from a service before checking the remaining fields.</summary>
    internal static MetricDashboardSource? Take(JsonObject service) =>
        service.Remove("dashboards", out var value) ? Read(value) : null;

    /// <summary>Reads a declared dashboard source.</summary>
    private static MetricDashboardSource Read(JsonNode? node)
    {
        var fields = Fields(node, "dashboard source", "directory", "defaultWindow", "emptyUntilPopulated", "quietWhenHealthy");
        return new MetricDashboardSource(Text(fields["directory"], "directory"), Text(fields["defaultWindow"], "defaultWindow"),
            Sequence(fields, "emptyUntilPopulated", Panel), Sequence(fields, "quietWhenHealthy", Panel));
    }

    private static MetricPanelExpectation Panel(JsonNode? node)
    {
        var fields = Fields(node, "dashboard panel", "board", "title", "expression", "reason");
        return new MetricPanelExpectation(Text(fields["board"], "board"), Text(fields["title"], "title"),
            Text(fields["expression"], "expression"), Text(fields["reason"], "reason"));
    }
}
