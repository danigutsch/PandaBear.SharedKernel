using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Composes the Aspire model shared by local execution and the Docker Compose publisher.</summary>
internal static class SiteComposition
{
    /// <summary>Projects the validated site services for one host into the AppHost.</summary>
    internal static void Add(IDistributedApplicationBuilder builder, Inventory inventory, string host, bool disposable,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? scrapeFiles = null, string? runDirectory = null)
    {
        var environment = builder.AddDockerComposeEnvironment("compose");
        environment.Resource.DashboardEnabled = false;
        var services = inventory.Services.Where(service => service.Host == host).OrderBy(service => service.Id, StringComparer.Ordinal).ToArray();
        var databases = services.OfType<PostgresService>().ToDictionary(service => service.Id, service => AddDatabase(builder, service, disposable), StringComparer.Ordinal);
        var addresses = inventory.Hosts.Single(item => item.Id == host).Addresses;
        RestServerComposition.AddForHost(builder, services, addresses, disposable);
        foreach (var service in services.OfType<VictoriaMetricsService>())
        {
            var metrics = TelemetryComposition.AddMetrics(builder, service, addresses, disposable);
            if (service.Scrape is { } scrape)
            {
                MetricsScraping.Configure(metrics, scrape, runDirectory);
            }
        }

        if (scrapeFiles is { Count: > 0 })
        {
            MetricsScraping.WriteFiles(environment, services.OfType<VictoriaMetricsService>().Where(service => service.Scrape is not null).ToArray(), scrapeFiles, runDirectory);
        }

        foreach (var service in services.OfType<VictoriaLogsService>())
        {
            TelemetryComposition.AddLogs(builder, service, addresses, disposable);
        }

        foreach (var service in services.OfType<ForgejoService>())
        {
            AddForgejo(builder, databases[service.Database], service, addresses, disposable);
        }
    }

    private static IResourceBuilder<PostgresDatabaseResource> AddDatabase(IDistributedApplicationBuilder builder, PostgresService service, bool disposable)
    {
        var password = builder.AddParameter(service.PasswordParameter, secret: true);
        var server = builder.AddPostgres(service.Id, password: password)
            .WithImageTag("18.6-trixie")
            .WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42")
            .WithEnvironment("POSTGRES_DB", service.DatabaseName)
            .PublishAsDockerComposeService((_, container) =>
            {
                container.Restart = "unless-stopped";
                container.Ports.Clear();
                container.Volumes.Add(Bind(service.StorageRoot, "/var/lib/postgresql"));
                container.Healthcheck = new Healthcheck
                {
                    Test = ["CMD", "pg_isready", "-U", "postgres", "-d", service.DatabaseName],
                    Interval = "10s",
                    Timeout = "5s",
                    Retries = 10,
                    StartPeriod = "20s"
                };
            });
        if (!disposable && builder.ExecutionContext.IsRunMode)
        {
            server.WithBindMount(service.StorageRoot, "/var/lib/postgresql");
        }

        return server.AddDatabase(service.Id + "-db", service.DatabaseName);
    }

    private static void AddForgejo(
        IDistributedApplicationBuilder builder, IResourceBuilder<PostgresDatabaseResource> database,
        ForgejoService service, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        var publishedEndpoint = PublishedEndpoint(addresses, service.HttpNetwork, service.HttpPort);
        var rootUrl = service.ExternalUrl is { } externalUrl
            ? externalUrl.AbsoluteUri.TrimEnd('/') + "/"
            : builder.ExecutionContext.IsRunMode
                ? string.Create(CultureInfo.InvariantCulture, $"http://localhost:{service.HttpPort}/")
                : $"http://{publishedEndpoint}/";
        var server = builder.AddForgejo(service.Id, database)
            .WithEndpoint("http", endpoint => endpoint.Port = service.HttpPort)
            .WithEnvironment("FORGEJO__server__ROOT_URL", rootUrl)
            .PublishAsDockerComposeService((_, container) =>
            {
                container.Restart = "unless-stopped";
                container.Ports.Clear();
                container.Ports.Add($"{publishedEndpoint}:3000");
                if (service.Ssh is { } ssh)
                {
                    container.Ports.Add($"{PublishedEndpoint(addresses, ssh.Network, ssh.Port)}:2222");
                }

                container.Volumes.Add(Bind(service.StorageRoot + "/data", "/var/lib/gitea"));
                container.Volumes.Add(Bind(service.StorageRoot + "/config", "/etc/gitea"));
                container.DependsOn[service.Database].Condition = "service_healthy";
                container.Healthcheck = new Healthcheck
                {
                    Test = ["CMD", "curl", "-fsS", "-o", "/dev/null", "http://localhost:3000/api/healthz"],
                    Interval = "10s",
                    Timeout = "5s",
                    Retries = 10,
                    StartPeriod = "20s"
                };
            });
        if (service.Ssh is { } sshEndpoint)
        {
            server.WithSshEndpoint(sshEndpoint.Host, sshEndpoint.Port);
        }

        if (!disposable && builder.ExecutionContext.IsRunMode)
        {
            server.WithBindMount(service.StorageRoot + "/data", "/var/lib/gitea")
                .WithBindMount(service.StorageRoot + "/config", "/etc/gitea");
        }
    }

    /// <summary>Formats the selected host address and port for the Compose publisher.</summary>
    internal static string PublishedEndpoint(IReadOnlyList<InventoryAddress> addresses, string network, int port)
    {
        var address = addresses.Single(item => item.NetworkId == network).Value;
        var host = address.Contains(':', StringComparison.Ordinal) ? $"[{address}]" : address;
        return string.Create(CultureInfo.InvariantCulture, $"{host}:{port}");
    }

    /// <summary>Creates a writable bind for a declared persistent directory.</summary>
    internal static Volume Bind(string source, string target)
        => new() { Name = target, Type = "bind", Source = source, Target = target, ReadOnly = false };
}
