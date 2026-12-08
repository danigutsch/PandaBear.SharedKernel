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
        ServiceHttpEndpoint? http = null;
        if (service.ContainsKey("httpPort") || service.ContainsKey("httpNetwork"))
        {
            http = new ServiceHttpEndpoint(Field("httpNetwork"), Integer(service, "httpPort"));
            service.Remove("httpNetwork");
            service.Remove("httpPort");
        }

        if (type == "victoriametrics")
        {
            Fields(service, "VictoriaMetrics service", "id", "type", "host", "storageRoot", "retentionDays");
            return new VictoriaMetricsService(Field("id"), Field("host"), Field("storageRoot"), Integer(service, "retentionDays")) { Http = http };
        }

        Fields(service, "VictoriaLogs service", "id", "type", "host", "storageRoot", "retentionDays", "maxDiskBytes", "username", "passwordParameter", "passwordSecret", "journalStreamFields");
        if (!long.TryParse(Field("maxDiskBytes"), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
        {
            throw new FormatException("Expected a whole number of bytes for maxDiskBytes.");
        }

        return new VictoriaLogsService(Field("id"), Field("host"), Field("storageRoot"), Integer(service, "retentionDays"), bytes,
            Field("username"), new ServicePassword(Field("passwordParameter"), Field("passwordSecret")))
        {
            Http = http,
            JournalStreamFields = Sequence(service, "journalStreamFields", item => Text(item, "journal stream field"))
        };
    }
}
