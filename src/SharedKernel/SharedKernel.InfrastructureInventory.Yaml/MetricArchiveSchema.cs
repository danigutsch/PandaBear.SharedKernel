using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads site-configured queries and the declaration of their required archive participants.</summary>
internal static class MetricArchiveSchema
{
    /// <summary>Extracts the declarations before the remaining service fields are validated.</summary>
    /// <exception cref="FormatException">A declaration has a missing, unknown or invalid field.</exception>
    internal static ArchiveMetricSource[] Take(JsonObject service)
    {
        if (!service.Remove("archiveChecks", out var value))
        {
            return [];
        }

        return value is JsonArray rows ? [.. rows.Select(Read)] : throw new FormatException("Expected a sequence of archive checks.");
    }

    private static ArchiveMetricSource Read(JsonNode? node)
    {
        var item = node as JsonObject ?? throw new FormatException("Expected an archive check mapping.");
        var unfinished = item.Remove("unfinished", out var optional) ? Text(optional, "unfinished") : null;
        var fields = Fields(item, "archive check", "name", "step", "maxAgeSeconds", "age", "count", "roster");
        var roster = fields["roster"] as JsonObject ?? throw new FormatException("Expected an archive roster mapping.");
        var grouped = roster.ContainsKey("label");
        _ = grouped ? Fields(roster, "archive roster", "file", "field", "member", "enabled", "label")
            : Fields(roster, "archive flag", "file", "field");
        var source = new ArchiveMetricRoster(Text(roster["file"], "file"), Text(roster["field"], "field"),
            grouped ? Text(roster["member"], "member") : null, grouped ? Text(roster["enabled"], "enabled") : null,
            grouped ? Text(roster["label"], "label") : null);
        return new ArchiveMetricSource(Text(fields["name"], "name"), Text(fields["step"], "step"), Integer(fields, "maxAgeSeconds"),
            Text(fields["age"], "age"), Text(fields["count"], "count"), unfinished, source);
    }
}
