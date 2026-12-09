using System.Text.Json.Nodes;
using SharedKernel.VictoriaMetrics;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the freshness bounds and health rules for a site-selected metrics store.</summary>
internal static class AssessmentSchema
{
    /// <summary>Reads the site's required signals and their value domains and thresholds.</summary>
    /// <exception cref="FormatException">The policy is incomplete or invalid.</exception>
    internal static MetricAssessmentPolicy Read(JsonNode? node)
    {
        var fields = Fields(node, "assessment", "maxAgeSeconds", "futureToleranceSeconds", "signals");
        if (fields["signals"] is not JsonObject entries)
        {
            throw new FormatException("Expected a mapping of required signals to health rules.");
        }

        var rules = entries.ToDictionary(pair => pair.Key, pair => Rule(pair.Value), StringComparer.Ordinal);
        try
        {
            return new MetricAssessmentPolicy(Integer(fields, "maxAgeSeconds"), Integer(fields, "futureToleranceSeconds"), rules);
        }
        catch (ArgumentException error)
        {
            throw new FormatException("Supply valid freshness bounds and one to 128 named health rules.", error);
        }
    }

    private static MetricHealthRule Rule(JsonNode? node)
    {
        if (node is not JsonObject rule || !rule.Remove("domain", out var declared) || rule.Count != 1)
        {
            throw new FormatException("A health rule requires a domain and one comparison.");
        }

        var entry = rule.Single();
        return MetricHealthRule.Parse(Text(declared, "domain"), entry.Key, Text(entry.Value, "threshold"));
    }
}
