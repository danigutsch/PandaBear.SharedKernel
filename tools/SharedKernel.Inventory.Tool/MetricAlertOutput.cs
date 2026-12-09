using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Relates remote-written alert state to the actual rules mounted by the evaluator.</summary>
internal static class MetricAlertOutput
{
    /// <summary>Reports whether the evaluator’s own native liveness sample can support the alert list.</summary>
    internal static void Evaluator(TextWriter output, Result<JsonElement> health)
    {
        if (health.IsFailure)
        {
            output.WriteLine("NOTE  The evaluator's own liveness could not be read. The alert list may be stale.");
            return;
        }

        var data = health.Value;
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array
            || result.GetArrayLength() != 1 || !result[0].TryGetProperty("value", out var point) || point.ValueKind != JsonValueKind.Array || point.GetArrayLength() < 2)
        {
            output.WriteLine("NOTE  The evaluator has no unambiguous liveness reading. An empty alert list proves nothing.");
            return;
        }

        if (MetricQueryOutput.Number(point[1].GetString()!) != 1)
        {
            output.WriteLine("NOTE  The evaluator is DOWN. The alert list is its last written state.");
        }
    }

    /// <summary>Displays alert labels and corresponding rule expressions in state and name order.</summary>
    internal static void Alerts(TextWriter output, JsonElement rows, JsonArray catalog, string directory, Uri origin)
    {
        var rules = catalog.OfType<JsonObject>().Where(row => row["alert"] is not null)
            .ToLookup(row => row["alert"]!.GetValue<string>(), StringComparer.Ordinal);
        var labels = rows.EnumerateArray().Select(row => row.GetProperty("metric"))
            .OrderBy(row => Field(row, "alertstate"), StringComparer.Ordinal).ThenBy(row => Field(row, "alertname"), StringComparer.Ordinal);
        foreach (var row in labels)
        {
            var name = Field(row, "alertname");
            output.WriteLine(FormattableString.Invariant($"{Field(row, "alertstate").ToUpperInvariant(),-8} {name}"));
            var extra = MetricQueryOutput.Labels(row, alert: true);
            if (extra != "{}")
            {
                output.WriteLine("         labels: " + extra);
            }

            var rule = rules[name].LastOrDefault();
            if (rule is null)
            {
                output.WriteLine("         rule: NOT in " + Path.GetFileName(directory) + "/ — this checkout cannot show what the alert claims");
                continue;
            }

            output.WriteLine("         expr: " + (rule["expr"]?.GetValue<string>() ?? "?"));
            Optional(output, "         for: ", rule["for"]);
            Optional(output, "         summary: ", rule["annotations"]?["summary"]);
        }

        output.WriteLine(FormattableString.Invariant($"({rows.GetArrayLength()} alerts — {origin.AbsoluteUri.TrimEnd('/')})"));
    }

    /// <summary>Prints filtered mounted rules with their source filenames and groups.</summary>
    internal static void Rules(TextWriter output, JsonArray catalog, string? name, bool json)
    {
        var rules = catalog.OfType<JsonObject>().Where(row => name is null || RuleName(row).Contains(name, StringComparison.Ordinal)).ToArray();
        if (json)
        {
            MetricQueryOutput.Json(output, new JsonArray(rules.Select(row => row.DeepClone()).ToArray()));
            return;
        }

        (string?, string?) previous = (null, null);
        foreach (var rule in rules)
        {
            var file = rule["file"]!.GetValue<string>();
            var group = rule["group"]!.GetValue<string>();
            if (previous != (file, group))
            {
                output.WriteLine($"# {group}  ({file})");
                previous = (file, group);
            }

            output.WriteLine("  " + (rule["alert"] is null ? "record " : "alert ") + RuleName(rule));
            output.WriteLine("    expr: " + (rule["expr"]?.GetValue<string>() ?? "?"));
            Optional(output, "    for: ", rule["for"]);
            Optional(output, "    severity: ", rule["labels"]?["severity"]);
        }
    }

    private static string RuleName(JsonObject row) => (row["alert"] ?? row["record"])!.GetValue<string>();

    private static string Field(JsonElement labels, string key) => labels.TryGetProperty(key, out var value) ? value.GetString() ?? "?" : "?";

    private static void Optional(TextWriter output, string prefix, JsonNode? value)
    {
        if (value is not null)
        {
            output.WriteLine(prefix + value.GetValue<string>());
        }
    }
}
