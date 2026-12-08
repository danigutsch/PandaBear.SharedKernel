using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks VictoriaLogs settings that cannot be inferred from service placement.</summary>
internal static class TelemetryValidation
{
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
