using System.Text;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using Aspire.Hosting.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.IO;

namespace SharedKernel.SiteAppHost;

/// <summary>Publishes the checked scrape file and discovery directory as native read-only bind mounts.</summary>
internal static class MetricsScraping
{
    /// <summary>Configures equivalent read-only mounts and secret parameters in local runs and published Compose projects.</summary>
    internal static void Configure(IResourceBuilder<ContainerResource> metrics, MetricsScrapeConfiguration scrape, string? runDirectory)
    {
        metrics.WithArgs("-promscrape.config=/etc/prometheus/scrape.yml", "-promscrape.configCheckInterval=1m", "-promscrape.fileSDCheckInterval=15s");
        foreach (var binding in scrape.Credentials)
        {
            var credential = metrics.ApplicationBuilder.AddParameter(binding.Password.Parameter, secret: true);
            metrics.WithEnvironment("SITE_SCRAPE_" + binding.Password.ComposeVariable, credential);
        }

        foreach (var (name, value) in scrape.Usernames)
        {
            metrics.WithEnvironment("SITE_USERNAME_" + name, value);
        }

        var relative = MetricsScrapeFiles.PublishedDirectory(scrape);
        AddBind("scrape.yml", "/etc/prometheus/scrape.yml");
        AddBind("targets", "/etc/victoriametrics/targets");

        void AddBind(string name, string target)
        {
            var file = relative + "/" + name;
            if (runDirectory is not null)
            {
                metrics.WithBindMount(RepositoryPath.Parse(file).ResolveUnder(runDirectory), target, isReadOnly: true);
            }

            metrics.PublishAsDockerComposeService((_, node) =>
                node.Volumes.Add(new Volume { Name = target, Type = "bind", Source = "./" + file, Target = target, ReadOnly = true }));
        }
    }

    /// <summary>Writes project-relative companion files in the Compose publisher's selected output directory or the local run directory.</summary>
    internal static void WriteFiles(IResourceBuilder<DockerComposeEnvironmentResource> environment, VictoriaMetricsService[] services,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> snapshots, string? runDirectory)
    {
        if (runDirectory is not null)
        {
            Write(runDirectory, CancellationToken.None);
            return;
        }

        environment.ApplicationBuilder.Pipeline.AddStep("publish-metrics-scrape-files", context =>
        {
            var output = context.Services.GetRequiredService<IPipelineOutputService>().GetOutputDirectory();
            Write(output, context.CancellationToken);
            return Task.CompletedTask;
        }, requiredBy: WellKnownPipelineSteps.Publish);

        void Write(string output, CancellationToken token)
        {
            foreach (var service in services)
            {
                token.ThrowIfCancellationRequested();
                var directory = MetricsScrapeFiles.PublishedDirectory(service.Scrape!);
                var targets = RepositoryPath.Parse(directory + "/targets").ResolveUnder(output);
                Directory.CreateDirectory(targets);
                var files = snapshots[service.Id];
                var expected = service.Scrape!.Targets.Select(item => Path.GetFileName(item.Path)).ToHashSet(StringComparer.Ordinal);
                if (Directory.EnumerateFileSystemEntries(targets).Any(path => !expected.Contains(Path.GetFileName(path))))
                {
                    throw new IOException("The published discovery directory contains an undeclared file.");
                }

                foreach (var (target, contents) in files)
                {
                    var path = RepositoryPath.Parse(directory + "/" + MetricsScrapeFiles.PublishedFile(target)).ResolveUnder(output);
                    AtomicFile.Replace(path, Encoding.UTF8.GetBytes(contents));
                }
            }
        }
    }
}
