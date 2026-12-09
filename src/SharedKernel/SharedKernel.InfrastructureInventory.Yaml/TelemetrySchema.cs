using System.Globalization;
using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the native retention, exposure and authentication settings for telemetry storage.</summary>
internal static class TelemetrySchema
{
    /// <summary>Reads one VictoriaMetrics or VictoriaLogs service declaration.</summary>
    /// <exception cref="FormatException">The type or a service field is invalid.</exception>
    internal static InventoryService Read(string type, JsonObject service)
    {
        if (type is not ("victoriametrics" or "victorialogs"))
        {
            throw new FormatException("Unsupported service type.");
        }

        string Field(string name) => Text(service[name], name);
        string[] networks = [];
        if (service.Remove("externalNetworks", out var attached))
        {
            networks = attached is JsonArray values ? [.. values.Select(value => Text(value, "network name"))]
                : throw new FormatException("Expected a sequence of external networks.");
        }

        ServiceHttpEndpoint? http = null;
        if (service.ContainsKey("httpPort") || service.ContainsKey("httpNetwork"))
        {
            http = new ServiceHttpEndpoint(Field("httpNetwork"), Integer(service, "httpPort"));
            service.Remove("httpNetwork");
            service.Remove("httpPort");
        }

        if (type == "victoriametrics")
        {
            var scrape = service.Remove("scrape", out var declaration) ? ReadScrape(declaration) : null;
            var observations = service.Remove("observations", out var selected)
                ? ReadObservations(selected) : new Dictionary<string, string>(StringComparer.Ordinal);
            var assessment = service.Remove("assessment", out var policy) ? AssessmentSchema.Read(policy) : null;
            var rules = service.Remove("rules", out var source) ? ReadRules(source) : null;
            var dashboards = DashboardSchema.Take(service);
            var archives = MetricArchiveSchema.Take(service);
            Fields(service, "VictoriaMetrics service", "id", "type", "host", "storageRoot", "retentionDays");
            return new VictoriaMetricsService(Field("id"), Field("host"), Field("storageRoot"), Integer(service, "retentionDays"))
            {
                Http = http,
                Scrape = scrape,
                ExternalNetworks = networks,
                Observations = observations,
                Assessment = assessment,
                Rules = rules,
                ArchiveChecks = archives,
                Dashboards = dashboards
            };
        }

        Fields(service, "VictoriaLogs service", "id", "type", "host", "storageRoot", "retentionDays", "maxDiskBytes", "username", "passwordParameter", "passwordSecret", "journalStreamFields");
        if (!long.TryParse(Field("maxDiskBytes"), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
        {
            throw new FormatException("Expected a whole number of bytes for maxDiskBytes.");
        }

        return new VictoriaLogsService(Field("id"), Field("host"), Field("storageRoot"), Integer(service, "retentionDays"), bytes,
            Field("username"), new ServicePassword(Field("passwordParameter"), Field("passwordSecret")))
        {
            ExternalNetworks = networks,
            Http = http,
            JournalStreamFields = Sequence(service, "journalStreamFields", item => Text(item, "journal stream field"))
        };
    }

    private static MetricRuleSource ReadRules(JsonNode? node)
    {
        var fields = Fields(node, "metrics rule source", "directory", "evaluatorQuery");
        return new MetricRuleSource(Text(fields["directory"], "directory"), Text(fields["evaluatorQuery"], "evaluatorQuery"));
    }

    private static Dictionary<string, string> ReadObservations(JsonNode? node) =>
        node is JsonObject entries ? entries.ToDictionary(entry => entry.Key, entry => Text(entry.Value, "observation selector"), StringComparer.Ordinal)
            : throw new FormatException("Expected a mapping of observation names to MetricsQL selectors.");

    private static MetricsScrapeConfiguration ReadScrape(JsonNode? node)
    {
        IReadOnlyDictionary<string, string> usernames = new Dictionary<string, string>(StringComparer.Ordinal);
        if (node is JsonObject mapping && mapping.Remove("usernames", out var declared))
        {
            usernames = declared is JsonObject entries ? entries.ToDictionary(entry => entry.Key, entry => Text(entry.Value, "username"), StringComparer.Ordinal)
                : throw new FormatException("Expected public username substitutions to form a mapping.");
        }

        var scrape = Fields(node, "scrape", "config", "targets", "credentials");
        return new MetricsScrapeConfiguration(ReadFile(scrape["config"]), Sequence(scrape, "targets", ReadFile), Sequence(scrape, "credentials", item =>
        {
            var fields = Fields(item, "scrape credential", "variable", "parameter", "secret");
            return new MetricsScrapeCredential(Text(fields["variable"], "variable"), new ServicePassword(Text(fields["parameter"], "parameter"), Text(fields["secret"], "secret")));
        }))
        {
            Usernames = usernames
        };
    }

    private static MetricsScrapeFile ReadFile(JsonNode? node)
    {
        var fields = Fields(node, "scrape file", "path", "sha256");
        return new MetricsScrapeFile(Text(fields["path"], "path"), Text(fields["sha256"], "sha256"));
    }
}
