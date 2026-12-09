using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates source-owned archive cadences, observation expressions and membership declarations.</summary>
internal static class MetricArchiveValidation
{
    /// <summary>Checks archive names, cadences, native queries and membership bindings.</summary>
    internal static void Validate(VictoriaMetricsService service, string field, ValidationErrors errors)
    {
        if (service.ArchiveChecks.Count > 128)
        {
            errors.Add(field, "At most 128 archive producers can be configured per store.");
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (var archive in service.ArchiveChecks)
        {
            var roster = archive.Roster;
            if (!Text(archive.Name) || !names.Add(archive.Name) || !GrafanaMetricDashboard.IsWindow(archive.Step) || archive.MaxAgeSeconds <= 0
                || !Text(archive.Age) || !Text(archive.Count) || archive.Unfinished is not null && !Text(archive.Unfinished)
                || !RepositoryPath.IsValid(roster.File) || !Text(roster.File) || !Text(roster.Field) || !ValidGroup(roster))
            {
                errors.Add(field, "Declare distinct archive sources with positive cadences, native queries and an explicit membership declaration.");
            }
        }
    }

    private static bool ValidGroup(ArchiveMetricRoster roster) => roster.Label is null ? roster.Member is null && roster.Enabled is null
        : Text(roster.Label) && Text(roster.Member) && Text(roster.Enabled) && roster.Member != roster.Enabled;

    private static bool Text(string? value) => !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}
