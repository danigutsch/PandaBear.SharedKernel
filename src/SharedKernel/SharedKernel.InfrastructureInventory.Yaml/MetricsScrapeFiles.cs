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

            ScrapeSubstitutions.Validate(root, variables);
            contents.Add("/etc/prometheus/scrape.yml", ScrapeSubstitutions.Expand(config, variables));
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
