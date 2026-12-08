using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Supplies one immutable scrape configuration and its discovery files to the native metrics engine.</summary>
internal static class MetricsScraping
{
    /// <summary>Configures equivalent file paths and secret parameters in local runs and published Compose projects.</summary>
    internal static void Configure(IResourceBuilder<ContainerResource> metrics, IResourceBuilder<DockerComposeEnvironmentResource> environment,
        MetricsScrapeConfiguration scrape, IReadOnlyDictionary<string, string> snapshots)
    {
        metrics.WithArgs("-promscrape.config=/etc/prometheus/scrape.yml", "-promscrape.configCheckInterval=1m", "-promscrape.fileSDCheckInterval=15s");
        foreach (var binding in scrape.Credentials)
        {
            var credential = metrics.ApplicationBuilder.AddParameter(binding.Password.Parameter, secret: true);
            metrics.WithEnvironment("SITE_SCRAPE_" + binding.Password.ComposeVariable, credential);
        }

        var index = 0;
        foreach (var (path, contents) in snapshots.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{metrics.Resource.Name}-scrape-{index++}");
            if (metrics.ApplicationBuilder.ExecutionContext.IsRunMode)
            {
                metrics.WithContainerFiles(path[..path.LastIndexOf('/', StringComparison.Ordinal)], [new ContainerFile { Name = Path.GetFileName(path), Contents = contents }]);
            }
            else
            {
                environment.ConfigureComposeFile(file => file.AddConfig(new Config { Name = name, Content = contents.Replace("$", "$$", StringComparison.Ordinal) }));
                metrics.PublishAsDockerComposeService((_, node) => node.AddConfig(new ConfigReference { Source = name, Target = path }));
            }
        }
    }
}
