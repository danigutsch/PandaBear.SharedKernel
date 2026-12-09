using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SharedKernel.Results;

namespace SharedKernel.VictoriaMetrics;

/// <summary>A file-provisioned Grafana dashboard whose targets can be checked against VictoriaMetrics.</summary>
/// <param name="Window">The dashboard's effective lookback duration.</param>
/// <param name="Queries">Configured targets in panel presentation order, including targets in collapsed rows.</param>
public sealed partial record GrafanaMetricDashboard(string Window, IReadOnlyList<GrafanaMetricQuery> Queries)
{
    /// <summary>Reads a dashboard and resolves each target with the provisioned time window and scrape interval.</summary>
    /// <param name="json">The Grafana dashboard JSON document.</param>
    /// <param name="defaultWindow">The site's fallback lookback for a non-relative time picker.</param>
    /// <param name="scrapeInterval">The store's native scrape period.</param>
    public static Result<GrafanaMetricDashboard> Read(ReadOnlyMemory<byte> json, string defaultWindow, TimeSpan scrapeInterval)
    {
        if (!IsWindow(defaultWindow) || scrapeInterval <= TimeSpan.Zero || scrapeInterval.Ticks % TimeSpan.TicksPerMillisecond != 0)
        {
            return Result.Error<GrafanaMetricDashboard>("Supply a positive dashboard window and a positive scrape interval in milliseconds.");
        }

        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var board = document.RootElement;
            var picker = board.TryGetProperty("time", out var time) && time.TryGetProperty("from", out var from) ? from.GetString() : null;
            var window = picker is not null && picker.StartsWith("now-", StringComparison.Ordinal) && IsWindow(picker[4..]) ? picker[4..] : defaultWindow;
            var variables = Variables(board);
            variables["__range"] = window;
            var milliseconds = 4 * (scrapeInterval.Ticks / TimeSpan.TicksPerMillisecond);
            variables["__rate_interval"] = milliseconds % 1000 == 0
                ? (milliseconds / 1000).ToString(CultureInfo.InvariantCulture) + "s" : milliseconds.ToString(CultureInfo.InvariantCulture) + "ms";
            List<GrafanaMetricQuery> queries = [];
            ReadPanels(board, variables, queries);
            return Result.Ok(new GrafanaMetricDashboard(window, queries.AsReadOnly()));
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
        {
            return Result.Error<GrafanaMetricDashboard>("The provisioned dashboard contains invalid JSON, panels or variables.");
        }
    }

    /// <summary>Checks Grafana's relative provisioned lookback format, such as 7d or 24h.</summary>
    public static bool IsWindow(string? value) => value is { Length: >= 2 } && "smhdwMy".Contains(value[^1], StringComparison.Ordinal)
        && ulong.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount != 0;

    /// <exception cref="FormatException">A dashboard variable is unnamed.</exception>
    private static Dictionary<string, string> Variables(JsonElement board)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        if (!board.TryGetProperty("templating", out var templating) || !templating.TryGetProperty("list", out var list))
        {
            return values;
        }

        foreach (var variable in list.EnumerateArray())
        {
            if (variable.TryGetProperty("current", out var current) && current.ValueKind == JsonValueKind.Object
                && current.TryGetProperty("value", out var value) && value.ValueKind != JsonValueKind.Null)
            {
                var name = variable.GetProperty("name").GetString() ?? throw new FormatException("Missing variable name.");
                values.Add(name, value.ValueKind == JsonValueKind.Array ? string.Join("|", value.EnumerateArray().Select(Scalar)) : Scalar(value));
            }
        }

        return values;
    }

    /// <exception cref="FormatException">A dashboard variable contains a non-scalar value.</exception>
    private static string Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        _ => throw new FormatException("Expected a scalar dashboard variable.")
    };

    private static void ReadPanels(JsonElement parent, Dictionary<string, string> values, List<GrafanaMetricQuery> queries)
    {
        if (!parent.TryGetProperty("panels", out var panels))
        {
            return;
        }

        foreach (var panel in panels.EnumerateArray())
        {
            if (panel.TryGetProperty("targets", out var targets))
            {
                ReadTargets(panel, targets, values, queries);
            }

            ReadPanels(panel, values, queries);
        }
    }

    /// <exception cref="FormatException">A target expression is null.</exception>
    private static void ReadTargets(JsonElement panel, JsonElement targets, Dictionary<string, string> values, List<GrafanaMetricQuery> queries)
    {
        var title = panel.TryGetProperty("title", out var name) ? name.GetString() ?? "(untitled)" : "(untitled)";
        foreach (var target in targets.EnumerateArray())
        {
            if (target.TryGetProperty("expr", out var expr))
            {
                var expression = expr.GetString() ?? throw new FormatException("Missing panel expression.");
                var resolved = Token().Replace(expression, match => values.GetValueOrDefault(match.Groups["name"].Value, match.Value));
                var unresolved = Token().Matches(resolved).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
                queries.Add(new GrafanaMetricQuery(title, expression, resolved, unresolved));
            }
        }
    }

    [GeneratedRegex(@"\$\{(?<name>[^}]+)\}|\$(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Token();
}
