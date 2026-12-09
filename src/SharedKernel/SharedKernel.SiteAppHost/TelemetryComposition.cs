using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Configures the vendor containers, HTTP listeners and retention settings for telemetry storage.</summary>
internal static class TelemetryComposition
{
    /// <summary>Projects the selected stores, their native files and additional deployment bridges.</summary>
    internal static void AddForHost(IDistributedApplicationBuilder builder, IResourceBuilder<DockerComposeEnvironmentResource> environment,
        InventoryService[] services, IReadOnlyList<InventoryAddress> addresses, bool disposable,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? scrapeFiles, string? runDirectory)
    {
        foreach (var name in services.SelectMany(service => service.ExternalNetworks).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            environment.ConfigureComposeFile(file => file.AddNetwork(new Network { Name = name, External = true }));
        }

        foreach (var service in services.OfType<VictoriaMetricsService>())
        {
            var metrics = AddMetrics(builder, service, addresses, disposable);
            if (service.Scrape is { } scrape)
            {
                MetricsScraping.Configure(metrics, scrape, runDirectory);
            }
        }

        var configured = services.OfType<VictoriaMetricsService>().Where(service => service.Scrape is not null).ToArray();
        if (configured.Length > 0 && scrapeFiles is not null)
        {
            MetricsScraping.WriteFiles(environment, configured, scrapeFiles, runDirectory);
        }

        foreach (var service in services.OfType<VictoriaLogsService>())
        {
            AddLogs(builder, service, addresses, disposable);
        }
    }

    /// <summary>Adds a VictoriaMetrics node that accepts Prometheus and OpenTelemetry samples.</summary>
    internal static IResourceBuilder<ContainerResource> AddMetrics(IDistributedApplicationBuilder builder, VictoriaMetricsService service, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        const string data = "/victoria-metrics-data";
        var metrics = builder.AddContainer(service.Id, "victoriametrics/victoria-metrics", "v1.155.0")
            .WithImageRegistry("docker.io")
            .WithImageSHA256("f60dc268b54ecf87f6e09d740c2b732838aa9193090cc741417c9f6386a130df")
            .WithArgs("-storageDataPath=" + data, Days(service.RetentionDays), "-opentelemetry.usePrometheusNaming");
        return Configure(metrics, service, service.Http, addresses, data, 8428, disposable)
            .PublishAsDockerComposeService((_, container) => container.Healthcheck = new Healthcheck
            {
                Test = ["CMD", "wget", "-qO", "/dev/null", "http://127.0.0.1:8428/health"],
                Interval = "30s",
                Timeout = "5s",
                Retries = 3,
                StartPeriod = "0s"
            });
    }

    /// <summary>Adds an authenticated VictoriaLogs node with disk and time retention limits.</summary>
    internal static void AddLogs(IDistributedApplicationBuilder builder, VictoriaLogsService service, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        const string data = "/victoria-logs-data";
        var password = builder.AddParameter(service.Password.Parameter, secret: true);
        var logs = builder.AddContainer(service.Id, "victoriametrics/victoria-logs", "v1.53.0")
            .WithImageRegistry("docker.io")
            .WithImageSHA256("251121fa882af99b95ba0c230a4a2f412ea602d2698c64a96c58dc9842bb755d")
            .WithEnvironment("VL_PASSWORD", password)
            .WithArgs("-storageDataPath=" + data, Days(service.RetentionDays), "-retention.maxDiskSpaceUsageBytes=" + service.MaxDiskBytes.ToString(CultureInfo.InvariantCulture),
                "-httpAuth.username=" + service.Username, "-httpAuth.password=%{VL_PASSWORD}", "-journald.streamFields=" + string.Join(',', service.JournalStreamFields));
        Configure(logs, service, service.Http, addresses, data, 9428, disposable);
    }

    private static IResourceBuilder<ContainerResource> Configure(IResourceBuilder<ContainerResource> node, InventoryService service, ServiceHttpEndpoint? http,
        IReadOnlyList<InventoryAddress> addresses, string data, int port, bool disposable)
    {
        node.WithHttpEndpoint(port: http?.Port, targetPort: port, name: "http")
            .WithHttpHealthCheck("/health", endpointName: "http")
            .PublishAsDockerComposeService((_, container) =>
            {
                container.Restart = "unless-stopped";
                foreach (var name in service.ExternalNetworks)
                {
                    container.Networks.Add(name);
                }
                container.StopGracePeriod = "30s";
                container.Ports.Clear();
                if (http is not null)
                {
                    var endpoint = SiteComposition.PublishedEndpoint(addresses, http.Network, http.Port);
                    container.Ports.Add(string.Create(CultureInfo.InvariantCulture, $"{endpoint}:{port}"));
                }

                container.Volumes.Add(SiteComposition.Bind(service.StorageRoot, data));
            });
        if (!disposable && node.ApplicationBuilder.ExecutionContext.IsRunMode)
        {
            node.WithBindMount(service.StorageRoot, data);
            foreach (var name in service.ExternalNetworks)
            {
                node.WithContainerRuntimeArgs("--network", name);
            }
        }

        return node;
    }

    private static string Days(int retention) => "-retentionPeriod=" + retention.ToString(CultureInfo.InvariantCulture) + "d";
}
