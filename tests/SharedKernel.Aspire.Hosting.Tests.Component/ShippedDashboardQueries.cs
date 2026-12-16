using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using SharedKernel.Documentation;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Lists the metric names, grouping and selector labels and span attributes that the shipped Grafana dashboards query.</summary>
internal static partial class ShippedDashboardQueries
{
    /// <summary>Reads every query of every shipped dashboard with the owner (dashboard and panel) that holds it.</summary>
    public static IReadOnlyList<(string Owner, string DatasourceType, string Expression)> All() =>
        [.. GrafanaDashboardCatalog.Dashboards.SelectMany(dashboard => PanelQueries(dashboard.Uid).Concat(VariableQueries(dashboard.Uid)))];

    /// <summary>Extracts the metric series names that a PromQL expression selects.</summary>
    public static IEnumerable<string> Metrics(string expression) => GrafanaDashboardContract.MetricNames(expression);

    /// <summary>Extracts the label names that a PromQL expression groups by or matches.</summary>
    public static IEnumerable<string> Labels(string expression)
    {
        var unquoted = StringLiteral().Replace(expression, "\"\"");
        var grouped = GroupingClause().Matches(unquoted)
            .SelectMany(match => match.Groups["labels"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        var matched = SelectorLabel().Matches(unquoted).Select(match => match.Groups["label"].Value);
        return grouped.Concat(matched).Distinct(StringComparer.Ordinal);
    }

    /// <summary>Extracts the dotted span attribute names that a TraceQL expression reads.</summary>
    public static IEnumerable<string> SpanAttributes(string expression) =>
        SpanAttribute().Matches(expression).Select(match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal);

    private static IEnumerable<(string Owner, string DatasourceType, string Expression)> PanelQueries(string uid) =>
        GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson(uid))
            .Select(target => ($"{uid}/{target.Panel}", target.DatasourceType, target.Expression));

    private static IEnumerable<(string Owner, string DatasourceType, string Expression)> VariableQueries(string uid)
    {
        using var dashboard = JsonDocument.Parse(GrafanaDashboardCatalog.ReadJson(uid));
        if (!dashboard.RootElement.TryGetProperty("templating", out var templating))
        {
            return [];
        }

        return [.. templating.GetProperty("list").EnumerateArray()
            .Where(variable => variable.TryGetProperty("query", out var query) && query.TryGetProperty("query", out _))
            .Select(variable => ($"{uid}/${variable.GetProperty("name").GetString()}", "prometheus", VariableMetricQuery(variable.GetProperty("query").GetProperty("query").GetString()!)))];
    }

    private static string VariableMetricQuery(string labelValues) => LabelValues().Replace(labelValues, "max by (${label}) (${metric})");

    [GeneratedRegex(@"""(?:\\.|[^""\\])*""", RegexOptions.CultureInvariant)]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"\b(?:by|without)\s*\((?<labels>[^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex GroupingClause();

    [GeneratedRegex(@"[{,]\s*(?<label>[a-zA-Z_][a-zA-Z0-9_]*)\s*(?:=~|!~|!=|=)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectorLabel();

    [GeneratedRegex(@"\bspan\.(?<name>[a-zA-Z_][a-zA-Z0-9_]*(?:\.[a-zA-Z_][a-zA-Z0-9_]*)*)", RegexOptions.CultureInvariant)]
    private static partial Regex SpanAttribute();

    [GeneratedRegex(@"^label_values\(\s*(?<metric>[a-zA-Z_:][a-zA-Z0-9_:]*)\s*,\s*(?<label>[a-zA-Z_][a-zA-Z0-9_]*)\s*\)$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelValues();
}
