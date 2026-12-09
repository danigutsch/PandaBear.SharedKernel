using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Maintains the document archive's PostgreSQL 17 data layout and private Redis queue.</summary>
internal static class PaperlessDependencies
{
    /// <summary>Adds the dedicated PostgreSQL role and database without publishing a database port.</summary>
    internal static IResourceBuilder<PostgresServerResource> Database(IDistributedApplicationBuilder builder, PaperlessService site, bool disposable)
    {
        var role = builder.AddParameter(site.Id + "-db-user", "paperless", publishValueAsDefault: true);
        var password = builder.AddParameter(site.Settings.DatabasePassword.Parameter, secret: true);
        var db = builder.AddPostgres(site.Id + "-db", role, password).WithImageTag("17.11")
            .WithImageSHA256("ff87138949ad9a46f32ff23bd6852b52ce024a13dffe9b4087be98292cdd3b4f").WithEnvironment("POSTGRES_DB", "paperless")
            .WithEnvironment("POSTGRES_USER", "paperless");
        return Persist(db, site.StorageRoot + "/postgres", "/var/lib/postgresql/data", ["CMD", "pg_isready", "-U", "paperless", "-d", "paperless"], disposable);
    }

    /// <summary>Adds the dedicated processing queue without publishing a Redis port.</summary>
    internal static IResourceBuilder<ContainerResource> Broker(IDistributedApplicationBuilder builder, PaperlessService site, bool disposable)
    {
        var broker = builder.AddContainer(site.Id + "-broker", "library/redis", "8.10.3").WithImageRegistry("docker.io")
            .WithImageSHA256("1f88291b4c57bdf249f02eb085a8669889b2d2954e91d4de5118a5da6b78dd53").WithEndpoint(targetPort: 6379, name: "redis");
        return Persist(broker, site.StorageRoot + "/redis", "/data", ["CMD", "redis-cli", "ping"], disposable);
    }

    private static IResourceBuilder<T> Persist<T>(IResourceBuilder<T> builder, string source, string target, List<string> probe, bool disposable) where T : ContainerResource
    {
        builder.PublishAsDockerComposeService((_, node) =>
        {
            node.Restart = "unless-stopped";
            node.Ports.Clear();
            node.Volumes.Add(SiteComposition.Bind(source, target));
            node.Healthcheck = new Healthcheck { Test = probe, Interval = "10s", Timeout = "5s", Retries = 10, StartPeriod = "15s" };
        });
        if (!disposable && builder.ApplicationBuilder.ExecutionContext.IsRunMode)
        {
            builder.WithBindMount(source, target);
        }

        return builder;
    }
}
