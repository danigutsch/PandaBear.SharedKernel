using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.Documentation;

/// <summary>Checks the static contract that provisioned Grafana dashboards follow and extracts the metrics their queries use.</summary>
public static partial class GrafanaDashboardContract
{
    private static readonly string[] RequiredHeadings = ["Purpose", "Audience", "Decision"];
    private static readonly string[] VerifyModes = ["data", "idle-ok"];
    private static readonly string[] PromQlKeywords = ["or", "and", "unless", "offset", "bool", "by", "without", "on", "ignoring", "inf", "nan"];

    /// <summary>Checks one dashboard against the contract.</summary>
    /// <param name="name">The dashboard file name without its extension.</param>
    /// <param name="dashboardJson">The dashboard JSON.</param>
    /// <returns>
    /// One message per violation: the UID differs from the name, the first panel is not a text panel with the Purpose, Audience and Decision headings,
    /// a data panel lacks a description, a query or a unit, panel IDs repeat, a query groups by an unbounded or personal dimension, or a panel
    /// declares an unknown <c>verify</c> mode. An empty list means the dashboard conforms.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="dashboardJson"/> is null.</exception>
    /// <exception cref="JsonException"><paramref name="dashboardJson"/> is not valid JSON.</exception>
    public static IReadOnlyList<string> Check(string name, string dashboardJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(dashboardJson);

        using var document = JsonDocument.Parse(dashboardJson);
        var root = document.RootElement;
        var violations = new List<string>();
        if (!root.TryGetProperty("uid", out var uid) || !string.Equals(uid.GetString(), name, StringComparison.Ordinal))
        {
            violations.Add($"{name}: uid differs from the file name");
        }

        if (!root.TryGetProperty("panels", out var panelsElement) || panelsElement.ValueKind != JsonValueKind.Array || panelsElement.GetArrayLength() == 0)
        {
            violations.Add($"{name}: no panels");
            return violations;
        }

        var panels = panelsElement.EnumerateArray().ToArray();
        CheckPurposePanel(name, panels[0], violations);
        CheckPanelIds(name, panels, violations);
        foreach (var panel in panels.Skip(1).Where(panel => TypeOf(panel) is not ("row" or "text")))
        {
            CheckDataPanel(name, panel, violations);
        }

        return violations;
    }

    /// <summary>Extracts the metric names that a PromQL expression selects, ignoring labels, literals, functions and Grafana variables.</summary>
    /// <param name="expression">The PromQL expression.</param>
    /// <returns>The metric names in order of appearance, possibly repeated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is null.</exception>
    public static IReadOnlyList<string> MetricNames(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);

        var stripped = StringLiteral().Replace(expression, string.Empty);
        stripped = GroupingClause().Replace(stripped, " ");
        stripped = SelectorBody().Replace(stripped, string.Empty);
        stripped = GrafanaVariable().Replace(stripped, " ");
        return [.. Identifier().Matches(stripped).Select(match => match.Value).Where(name => !PromQlKeywords.Contains(name))];
    }

    /// <summary>Strips the series, unit and counter suffixes from a Prometheus metric name.</summary>
    /// <param name="metric">The Prometheus metric name.</param>
    /// <returns>The base name that matches the OpenTelemetry instrument name once dots become underscores.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metric"/> is null.</exception>
    public static string BaseMetricName(string metric)
    {
        ArgumentNullException.ThrowIfNull(metric);

        var name = UnitSuffix().Replace(SeriesSuffix().Replace(metric, string.Empty), string.Empty);
        return name.EndsWith("_total", StringComparison.Ordinal) ? name[..^"_total".Length] : name;
    }

    /// <summary>Lists the query expressions of every target of a dashboard.</summary>
    /// <param name="dashboardJson">The dashboard JSON.</param>
    /// <returns>Each panel title with the datasource type and expression of one of its targets.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dashboardJson"/> is null.</exception>
    /// <exception cref="JsonException"><paramref name="dashboardJson"/> is not valid JSON.</exception>
    public static IReadOnlyList<(string Panel, string DatasourceType, string Expression)> Targets(string dashboardJson)
    {
        ArgumentNullException.ThrowIfNull(dashboardJson);

        using var document = JsonDocument.Parse(dashboardJson);
        var result = new List<(string, string, string)>();
        foreach (var panel in document.RootElement.GetProperty("panels").EnumerateArray().Where(panel => panel.TryGetProperty("targets", out _)))
        {
            foreach (var target in panel.GetProperty("targets").EnumerateArray())
            {
                var datasource = target.TryGetProperty("datasource", out var own) ? own : panel.GetProperty("datasource");
                var expression = target.TryGetProperty("expr", out var expr) ? expr.GetString()
                    : target.TryGetProperty("query", out var query) ? query.GetString() : null;
                result.Add((
                    panel.GetProperty("title").GetString() ?? string.Empty,
                    datasource.GetProperty("type").GetString() ?? string.Empty,
                    expression ?? string.Empty));
            }
        }

        return result.AsReadOnly();
    }

    private static void CheckPurposePanel(string name, JsonElement first, List<string> violations)
    {
        if (TypeOf(first) != "text")
        {
            violations.Add($"{name}: first panel is not text");
            return;
        }

        var content = first.TryGetProperty("options", out var options) && options.TryGetProperty("content", out var text)
            ? text.GetString() ?? string.Empty
            : string.Empty;
        violations.AddRange(RequiredHeadings
            .Where(heading => !content.Contains(heading, StringComparison.Ordinal))
            .Select(heading => $"{name}: missing {heading}"));
    }

    private static void CheckPanelIds(string name, JsonElement[] panels, List<string> violations)
    {
        var ids = panels.Select(panel => panel.TryGetProperty("id", out var id) ? id.GetInt32() : -1).ToArray();
        if (ids.Distinct().Count() != ids.Length || ids.Contains(-1))
        {
            violations.Add($"{name}: duplicate or missing panel ids");
        }
    }

    private static void CheckDataPanel(string name, JsonElement panel, List<string> violations)
    {
        var title = panel.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null;
        var type = TypeOf(panel);
        if (!panel.TryGetProperty("description", out var description) || string.IsNullOrWhiteSpace(description.GetString()))
        {
            violations.Add($"{name}/{title}: description");
        }

        if (!panel.TryGetProperty("targets", out var targets) || targets.GetArrayLength() == 0)
        {
            violations.Add($"{name}/{title}: targets");
        }

        if (type is not ("logs" or "table")
            && !(panel.TryGetProperty("fieldConfig", out var fieldConfig)
                && fieldConfig.TryGetProperty("defaults", out var defaults)
                && defaults.TryGetProperty("unit", out _)))
        {
            violations.Add($"{name}/{title}: unit");
        }

        if (panel.TryGetProperty("verify", out var verify) && !VerifyModes.Contains(verify.GetString()))
        {
            violations.Add($"{name}/{title}: verify mode");
        }

        if (panel.TryGetProperty("targets", out var queryTargets))
        {
            violations.AddRange(queryTargets.EnumerateArray()
                .Select(target => target.TryGetProperty("expr", out var expr) ? expr.GetString() ?? string.Empty : string.Empty)
                .Where(expr => ForbiddenGrouping().IsMatch(expr))
                .Select(expr => $"{name}/{title}: {expr}"));
        }
    }

    private static string? TypeOf(JsonElement panel) => panel.TryGetProperty("type", out var type) ? type.GetString() : null;

    [GeneratedRegex(@"by \([^)]*(trace_id|span_id|stream_id|event_id|exception|user|email)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenGrouping();

    [GeneratedRegex(@"_(bucket|count|sum)$", RegexOptions.CultureInvariant)]
    private static partial Regex SeriesSuffix();

    [GeneratedRegex(@"_(milliseconds|seconds)$", RegexOptions.CultureInvariant)]
    private static partial Regex UnitSuffix();

    [GeneratedRegex(@"""[^""]*""", RegexOptions.CultureInvariant)]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"\b(?:by|without|on|ignoring|group_left|group_right)\s*\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex GroupingClause();

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex SelectorBody();

    [GeneratedRegex(@"\$\w+", RegexOptions.CultureInvariant)]
    private static partial Regex GrafanaVariable();

    [GeneratedRegex(@"\b[a-z_][a-z0-9_]*\b(?!\s*\()", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
