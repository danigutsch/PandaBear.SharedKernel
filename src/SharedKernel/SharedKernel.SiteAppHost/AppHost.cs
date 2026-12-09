using Aspire.Hosting;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost;

/// <summary>Runs or publishes the service declarations for a selected host in a versioned site.</summary>
public static class AppHost
{
    /// <summary>Runs the AppHost using the normal Aspire arguments and the site and site-host configuration keys.</summary>
    /// <param name="args">AppHost arguments.</param>
    /// <returns>Zero on normal termination or one when the site cannot be used.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    public static async Task<int> Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var builder = DistributedApplication.CreateBuilder(args);
        var path = builder.Configuration["site"];
        var host = builder.Configuration["site-host"];
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(host))
        {
            await Console.Error.WriteLineAsync("Supply --site and --site-host or set the corresponding AppHost configuration keys.").ConfigureAwait(false);
            return 1;
        }

        var result = await InventoryYamlReader.ReadFile(path, CancellationToken.None).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            await Console.Error.WriteLineAsync(result.ErrorDetails!.Detail).ConfigureAwait(false);
            return 1;
        }

        var inventory = result.Value;
        if (!inventory.Services.Any(service => service.Host == host))
        {
            await Console.Error.WriteLineAsync("The selected host has no declared services.").ConfigureAwait(false);
            return 1;
        }

        Dictionary<string, IReadOnlyDictionary<string, string>> siteFiles = new(StringComparer.Ordinal);
        foreach (var service in inventory.Services.OfType<InfrastructureInventory.VictoriaMetricsService>().Where(service => service.Host == host && service.Scrape is not null))
        {
            var files = await MetricsScrapeFiles.Read(Path.GetDirectoryName(Path.GetFullPath(path))!, service.Scrape!, CancellationToken.None).ConfigureAwait(false);
            if (files.IsFailure)
            {
                await Console.Error.WriteLineAsync(files.ErrorDetails!.Detail).ConfigureAwait(false);
                return 1;
            }

            siteFiles.Add(service.Id, files.Value);
        }

        var siteRoot = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (!await RetainedSyncthingComposition.Verify(inventory.Services.Where(service => service.Host == host), siteRoot, builder.ExecutionContext.IsRunMode).ConfigureAwait(false))
        {
            return 1;
        }

        foreach (var service in inventory.Services.OfType<InfrastructureInventory.AuthentikService>().Where(service => service.Host == host))
        {
            if (service.StandbySystemIdentifier is not null && builder.ExecutionContext.IsRunMode)
            {
                await Console.Error.WriteLineAsync("Publish the standby Compose artifact and select its writer profile explicitly.").ConfigureAwait(false);
                return 1;
            }

            var files = await AuthentikBlueprintFiles.Read(siteRoot, service, CancellationToken.None).ConfigureAwait(false);
            if (files.IsFailure)
            {
                await Console.Error.WriteLineAsync(files.ErrorDetails!.Detail).ConfigureAwait(false);
                return 1;
            }

            siteFiles.Add(service.Id, files.Value);
        }

        var disposable = !string.Equals(builder.Configuration["disposable"], "false", StringComparison.OrdinalIgnoreCase);
        var runDirectory = builder.ExecutionContext.IsRunMode && siteFiles.Count > 0 ? Directory.CreateTempSubdirectory("site-config-") : null;
        try
        {
            SiteComposition.Add(builder, inventory, host, disposable && builder.ExecutionContext.IsRunMode, siteFiles, runDirectory?.FullName);
            var application = builder.Build();
            await using var lifetime = application.ConfigureAwait(false);
            await application.RunAsync().ConfigureAwait(false);
            return 0;
        }
        finally
        {
            runDirectory?.Delete(recursive: true);
        }
    }
}
