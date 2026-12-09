using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks native telemetry arguments, health checks, bind access and published listeners against the selected site.</summary>
internal static class TelemetryComposeInspector
{
    /// <summary>Checks the full VictoriaMetrics or VictoriaLogs deployment contract.</summary>
    internal static bool Matches(InventoryHost host, InventoryService service, JsonObject node, string image)
    {
        if (!InventoryComposeInspector.Keys(node, "image", "restart", "environment", "expose", "volumes", "networks", "healthcheck", "ports", "command", "stop_grace_period")
            || (string?)node["stop_grace_period"] != "30s" || node["volumes"] is not JsonArray mounts)
        {
            return false;
        }

        return service is VictoriaMetricsService metrics ? Metrics(host, metrics, node, image, mounts) : Logs(host, (VictoriaLogsService)service, node, image, mounts);
    }

    private static bool Metrics(InventoryHost host, VictoriaMetricsService metrics, JsonObject node, string image, JsonArray mounts)
    {
        const string data = "/victoria-metrics-data";
        var scrape = metrics.Scrape;
        List<string> args = ["-storageDataPath=" + data, Days(metrics.RetentionDays), "-opentelemetry.usePrometheusNaming"];
        if (scrape is not null)
        {
            args.AddRange(["-promscrape.config=/etc/prometheus/scrape.yml", "-promscrape.configCheckInterval=1m", "-promscrape.fileSDCheckInterval=15s"]);
            var directory = "./" + MetricsScrapeFiles.PublishedDirectory(scrape);
            if (!Bind(mounts, directory + "/scrape.yml", "/etc/prometheus/scrape.yml", "true")
                || !Bind(mounts, directory + "/targets", "/etc/victoriametrics/targets", "true"))
            {
                return false;
            }
        }

        return image == "docker.io/victoriametrics/victoria-metrics@sha256:f60dc268b54ecf87f6e09d740c2b732838aa9193090cc741417c9f6386a130df"
            && mounts.Count == (scrape is null ? 1 : 3) && Bind(mounts, metrics.StorageRoot, data, "false")
            && List(node["command"], args) && Ports(node, host, metrics.Http, "8428")
            && Environment(node, [.. metrics.Credentials.Select(item => ("SITE_SCRAPE_" + item.ComposeVariable, "${" + item.ComposeVariable + "}")),
                .. scrape?.Usernames.Select(entry => ("SITE_USERNAME_" + entry.Key, entry.Value)) ?? []])
            && MetricsReady(node["healthcheck"]);
    }

    private static bool MetricsReady(JsonNode? value) => value is JsonObject { Count: 5 } health
        && List(health["test"], ["CMD", "wget", "-qO", "/dev/null", "http://127.0.0.1:8428/health"])
        && (string?)health["interval"] == "30s" && (string?)health["timeout"] == "5s" && (string?)health["retries"] == "3" && (string?)health["start_period"] == "0s";

    private static bool Logs(InventoryHost host, VictoriaLogsService logs, JsonObject node, string image, JsonArray mounts)
    {
        return image == "docker.io/victoriametrics/victoria-logs@sha256:251121fa882af99b95ba0c230a4a2f412ea602d2698c64a96c58dc9842bb755d"
            && mounts.Count == 1 && Bind(mounts, logs.StorageRoot, "/victoria-logs-data", "false") && node["healthcheck"] is null
            && Ports(node, host, logs.Http, "9428") && Environment(node, [("VL_PASSWORD", "${" + logs.Password.ComposeVariable + "}")])
            && List(node["command"], ["-storageDataPath=/victoria-logs-data", Days(logs.RetentionDays),
                "-retention.maxDiskSpaceUsageBytes=" + logs.MaxDiskBytes.ToString(CultureInfo.InvariantCulture),
                "-httpAuth.username=" + logs.Username, "-httpAuth.password=%{VL_PASSWORD}", "-journald.streamFields=" + string.Join(',', logs.JournalStreamFields)]);
    }

    private static bool Ports(JsonObject node, InventoryHost host, ServiceHttpEndpoint? http, string port) =>
        List(node["expose"], [port]) && (http is null ? node["ports"] is null : List(node["ports"], [InventoryComposeInspector.Bind(host, http.Network, http.Port) + ":" + port]));

    private static bool Environment(JsonObject node, (string Name, string Value)[] expected)
    {
        if (node["environment"] is not JsonObject environment)
        {
            return node["environment"] is null && expected.Length == 0;
        }

        return environment.Count == expected.Length && expected.All(item => (string?)environment[item.Name] == item.Value);
    }

    private static bool Bind(JsonArray mounts, string source, string target, string readOnly) =>
        mounts.Any(item => item is JsonObject { Count: 4 } volume && (string?)volume["type"] == "bind" && (string?)volume["source"] == source
            && (string?)volume["target"] == target && (string?)volume["read_only"] == readOnly);

    private static bool List(JsonNode? node, IEnumerable<string> values) => node is JsonArray array && array.Select(item => (string?)item).SequenceEqual(values, StringComparer.Ordinal);

    private static string Days(int days) => "-retentionPeriod=" + days.ToString(CultureInfo.InvariantCulture) + "d";
}
