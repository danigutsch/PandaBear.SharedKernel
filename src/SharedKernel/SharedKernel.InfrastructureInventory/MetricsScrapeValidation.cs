using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates reviewed file inputs and distinct substitution names before they enter the publisher.</summary>
internal static class MetricsScrapeValidation
{
    /// <summary>Validates one site's native discovery artifacts.</summary>
    internal static void Validate(MetricsScrapeConfiguration scrape, string field, ValidationErrors errors)
    {
        if (!FileValid(scrape.Config))
        {
            errors.Add(field + ".config", "Supply the relative path and SHA-256 of the native scrape file.");
        }

        HashSet<string> targets = new(StringComparer.OrdinalIgnoreCase);
        if (scrape.Targets.Count > 128 || scrape.Targets.Any(file => !FileValid(file) || !targets.Add(Path.GetFileName(file.Path))))
        {
            errors.Add(field + ".targets", "Supply reviewed target files with distinct literal names.");
        }

        HashSet<string> variables = new(StringComparer.Ordinal);
        if (scrape.Credentials.Count > 64 || scrape.Credentials.Any(item => !Variable(item.Variable) || !variables.Add(item.Variable)))
        {
            errors.Add(field + ".credentials", "Supply distinct uppercase credential substitution names.");
        }

        if (scrape.Usernames.Count > 64 || scrape.Usernames.Any(entry => !Variable(entry.Key) || !variables.Add(entry.Key)
            || entry.Value is not { Length: > 0 and <= 256 } || entry.Value.Any(ch => ch is ':' or '$' or '%' || char.IsControl(ch))))
        {
            errors.Add(field + ".usernames", "Supply distinct substitution names and literal HTTP basic authentication usernames.");
        }
    }

    private static bool FileValid(MetricsScrapeFile file) => RepositoryPath.IsValid(file.Path)
        && file.Path.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '/' or '-' or '_' or '.')
        && file.Sha256 is { Length: 64 } && file.Sha256.All(char.IsAsciiHexDigit);

    private static bool Variable(string name) => name is { Length: > 0 and <= 128 } && char.IsAsciiLetterUpper(name[0])
        && name.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '_');
}
