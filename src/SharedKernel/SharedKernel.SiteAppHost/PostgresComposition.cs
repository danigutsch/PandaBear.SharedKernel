using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Publishes the shared PostgreSQL server and its dedicated application database.</summary>
internal static class PostgresComposition
{
    /// <summary>Projects the selected database and its independent persistent storage.</summary>
    internal static IResourceBuilder<PostgresDatabaseResource> Add(IDistributedApplicationBuilder builder, PostgresService service, bool disposable)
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
                container.Volumes.Add(SiteComposition.Bind(service.StorageRoot, "/var/lib/postgresql"));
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
}
