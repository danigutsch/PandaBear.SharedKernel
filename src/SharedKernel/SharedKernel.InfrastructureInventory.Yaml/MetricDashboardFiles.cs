using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;
using SharpYaml;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Loads provisioned Grafana dashboard JSON and the reviewed native scraper's actual interval.</summary>
public static class MetricDashboardFiles
{
    private const int FileLimit = 1024 * 1024;

    /// <summary>Reads the site's dashboard catalog, including empty directories, in native filename order.</summary>
    /// <param name="root">A trusted site root.</param>
    /// <param name="source">The declared dashboard directory and fallback picker window.</param>
    /// <param name="scrape">The native, checksum-pinned scrape configuration.</param>
    /// <param name="token">Cancels file reads.</param>
    /// <exception cref="ArgumentNullException">A declaration is null.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the read.</exception>
    public static async Task<Result<IReadOnlyDictionary<string, GrafanaMetricDashboard>>> Read(
        string root, MetricDashboardSource source, MetricsScrapeFile scrape, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scrape);
        try
        {
            var bytes = await VerifiedArtifact.Read(root, scrape.Path, scrape.Sha256, FileLimit, token).ConfigureAwait(false);
            var period = NativeScrapeInterval.Read(bytes);
            var directory = RepositoryPath.Parse(source.Directory).ResolveUnder(root);
            var files = Directory.EnumerateFiles(directory, "*.json").Take(257).Order(StringComparer.Ordinal).ToArray();
            if (files.Length > 256)
            {
                return Result.Error<IReadOnlyDictionary<string, GrafanaMetricDashboard>>("The dashboard directory exceeds 256 JSON files.");
            }

            var budget = 16 * FileLimit;
            SortedDictionary<string, GrafanaMetricDashboard> boards = new(StringComparer.Ordinal);
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                var path = RepositoryPath.Parse(source.Directory + "/" + name).ResolveUnder(root);
                var body = await BoundedReader.ReadFile(path, FileLimit, token).ConfigureAwait(false);
                if (body is null || (budget -= body.Length) < 0)
                {
                    return Result.Error<IReadOnlyDictionary<string, GrafanaMetricDashboard>>("The provisioned dashboard JSON exceeds its size limit.");
                }

                var board = GrafanaMetricDashboard.Read(body, source.DefaultWindow, period);
                if (board.IsFailure)
                {
                    return Result.Error<IReadOnlyDictionary<string, GrafanaMetricDashboard>>(board.ErrorDetails.Detail);
                }

                boards.Add(name, board.Value);
            }

            return Result.Ok<IReadOnlyDictionary<string, GrafanaMetricDashboard>>(boards);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or FormatException
            or InvalidOperationException or YamlException or OverflowException)
        {
            return Result.Error<IReadOnlyDictionary<string, GrafanaMetricDashboard>>("The reviewed scrape interval or provisioned dashboard files could not be read.");
        }
    }
}
