using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks VictoriaLogs settings that cannot be inferred from service placement.</summary>
internal static class TelemetryValidation
{
    /// <summary>Only telemetry stores may opt into additional existing bridges during deployment.</summary>
    internal static void ValidateNetworks(InventoryService service, InventoryHost? host, string field, ValidationErrors errors)
    {
        if (service.ExternalNetworks.Count == 0)
        {
            return;
        }

        var project = host?.Management?.Project;
        HashSet<string> distinct = new(StringComparer.Ordinal);
        if (service is not (VictoriaMetricsService or VictoriaLogsService) || service.ExternalNetworks.Any(name => !BridgeName(name) || name == project + "_aspire" || !distinct.Add(name)))
        {
            errors.Add(field + ".externalNetworks", "Supply distinct user-defined bridge names for a supported service.");
        }
    }

    private static bool BridgeName(string name) => name is { Length: > 0 and <= 255 } && char.IsAsciiLetterOrDigit(name[0])
        && name is not ("aspire" or "default" or "host" or "bridge" or "none" or "ingress")
        && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-');

    /// <summary>Checks the optional native query set before the site can be used.</summary>
    internal static void ValidateObservations(VictoriaMetricsService service, string field, ValidationErrors errors)
    {
        MetricArchiveValidation.Validate(service, field + ".archiveChecks", errors);
        MetricDashboardValidation.Validate(service, field + ".dashboards", errors);
        if (service.Rules is { } rules && (!RepositoryPath.IsValid(rules.Directory) || rules.Directory.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(rules.EvaluatorQuery)))
        {
            errors.Add(field + ".rules", "Declare a site-relative rule directory and a nonempty evaluator query.");
        }

        if (service.Observations.Count > 0 && !MetricSnapshotReader.ValidSelectors(service.Observations))
        {
            errors.Add(field + ".observations", "Supply up to 128 named MetricsQL selectors with nonempty expressions.");
        }

        if (service.Assessment is { } policy && policy.Signals.Keys.Any(name => !service.Observations.ContainsKey(name)))
        {
            errors.Add(field + ".assessment", "Each required signal must have a declared observation selector.");
        }
    }

    /// <summary>Checks the storage cap, HTTP username and systemd journal field names.</summary>
    internal static void ValidateLogs(VictoriaLogsService service, string field, ValidationErrors errors)
    {
        if (service.MaxDiskBytes <= 0)
        {
            errors.Add(field + ".maxDiskBytes", "Supply a positive byte limit for retained logs.");
        }

        if (string.IsNullOrEmpty(service.Username) || service.Username.Any(ch => ch is ':' or '$' or '%' || char.IsControl(ch)))
        {
            errors.Add(field + ".username", "Supply a literal HTTP basic authentication username.");
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        if (service.JournalStreamFields.Count == 0 || service.JournalStreamFields.Any(name => !names.Add(name) || !JournalField(name)))
        {
            errors.Add(field + ".journalStreamFields", "Supply distinct systemd journal field names for the log stream.");
        }
    }

    private static bool JournalField(string name) => name.Length is > 0 and <= 64 && !char.IsAsciiDigit(name[0])
        && name.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '_');
}
