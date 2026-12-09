using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SharpYaml;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the exact reviewed VictoriaMetrics configuration and discovery inputs from the site checkout.</summary>
public static class MetricsScrapeFiles
{
    private const int MaximumBytes = 512 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Gets the Compose-relative directory for a particular set of reviewed files and runtime substitutions.</summary>
    /// <param name="scrape">Validated file and credential declarations.</param>
    /// <returns>A content-addressed directory under the published project.</returns>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    public static string PublishedDirectory(MetricsScrapeConfiguration scrape)
    {
        ArgumentNullException.ThrowIfNull(scrape);
        var inputs = new StringBuilder("scrape-v1\n").Append(scrape.Config.Sha256.ToUpperInvariant()).Append('\n');
        foreach (var target in scrape.Targets.OrderBy(file => Path.GetFileName(file.Path), StringComparer.Ordinal))
        {
            inputs.Append(Path.GetFileName(target.Path)).Append(' ').Append(target.Sha256.ToUpperInvariant()).Append('\n');
        }

        foreach (var binding in scrape.Credentials.OrderBy(item => item.Variable, StringComparer.Ordinal))
        {
            inputs.Append('%').Append(binding.Variable).Append(' ').Append(binding.Password.ComposeVariable).Append('\n');
        }

        foreach (var name in scrape.Usernames.Keys.Order(StringComparer.Ordinal))
        {
            inputs.Append("user ").Append(name).Append('\n');
        }

        return "site-config/" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs.ToString())));
    }

    /// <summary>Gets the published file name for an entry returned by <see cref="Read"/>.</summary>
    /// <param name="nativePath">Container path from the verified scrape file map.</param>
    /// <returns>The file name relative to the published scrape directory.</returns>
    /// <exception cref="ArgumentException">The path is outside the two supported native locations.</exception>
    public static string PublishedFile(string nativePath)
    {
        const string prefix = "/etc/victoriametrics/targets/";
        if (nativePath == "/etc/prometheus/scrape.yml")
        {
            return "scrape.yml";
        }

        if (nativePath is not null && nativePath.StartsWith(prefix, StringComparison.Ordinal)
            && RepositoryPath.TryParse(nativePath[prefix.Length..], out var name) && !name.Value.Contains('/', StringComparison.Ordinal))
        {
            return "targets/" + name.Value;
        }

        throw new ArgumentException("Expected a verified scrape configuration or discovery file.", nameof(nativePath));
    }

    /// <summary>Resolves each native container path to the checked UTF-8 content the publisher can deploy.</summary>
    /// <param name="siteRoot">Directory containing the site YAML.</param>
    /// <param name="scrape">Validated file and credential declarations.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The deployment snapshots, or a diagnostic that omits their contents.</returns>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    public static async Task<Result<IReadOnlyDictionary<string, string>>> Read(string siteRoot, MetricsScrapeConfiguration scrape, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scrape);
        try
        {
            var variables = scrape.Credentials.ToDictionary(credential => credential.Variable, StringComparer.Ordinal);
            var contents = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var budget = MaximumBytes;
            var config = await ReadText(scrape.Config).ConfigureAwait(false);
            if (YamlDocumentReader.Read(config) is not JsonObject root || root["scrape_configs"] is not JsonArray)
            {
                throw new FormatException("Expected a scrape configuration.");
            }

            ScrapeSubstitutions.Validate(root, variables, scrape.Usernames);
            contents.Add("/etc/prometheus/scrape.yml", ScrapeSubstitutions.Expand(config, variables, scrape.Usernames));
            foreach (var target in scrape.Targets)
            {
                var value = await ReadText(target).ConfigureAwait(false);
                if (YamlDocumentReader.Read(value) is not JsonArray)
                {
                    throw new FormatException("Expected a file discovery sequence.");
                }

                contents.Add("/etc/victoriametrics/targets/" + Path.GetFileName(target.Path), value);
            }

            return Result.Ok<IReadOnlyDictionary<string, string>>(contents);

            async Task<string> ReadText(MetricsScrapeFile file)
            {
                var bytes = await VerifiedArtifact.Read(siteRoot, file.Path, file.Sha256, budget, ct).ConfigureAwait(false);
                budget -= bytes.Length;
                return StrictUtf8.GetString(bytes.Span);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or FormatException or YamlException)
        {
            return Result.Error<IReadOnlyDictionary<string, string>>("The reviewed scrape inputs or their credential references could not be verified.");
        }
    }
}
