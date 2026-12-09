using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Preserves the standby Compose profile whose application processes remain off while the database stays available.</summary>
internal static class AuthentikStandby
{
    private const string ReplicaGuard = """
        data=${PGDATA:?}
        [ -d "$data" ]
        [ ! -L "$data" ]
        [ "$(cat "$data/PG_VERSION")" = 18 ]
        [ -f "$data/standby.signal" ]
        [ ! -L "$data/standby.signal" ]
        actual=$(LC_ALL=C /usr/lib/postgresql/18/bin/pg_controldata "$data" | awk -F ': *' '$1 == "Database system identifier" {print $2}')
        [ "$actual" = "$1" ]
        exec /usr/local/bin/docker-entrypoint.sh postgres
        """;

    /// <summary>Requires the expected existing replica before the image's initialization entrypoint executes.</summary>
    internal static void GuardDatabase(IResourceBuilder<PostgresServerResource> database, string system)
    {
        database.PublishAsDockerComposeService((_, node) =>
        {
            node.StopGracePeriod = "120s";
            node.Entrypoint.Clear();
            node.Entrypoint.Add("/bin/sh");
            node.Command.Clear();
            foreach (var argument in new[] { "-eu", "-c", ReplicaGuard.Replace("$", "$$", StringComparison.Ordinal), "verify-replica", system })
            {
                node.Command.Add(argument);
            }
        });
    }

    /// <summary>Applies the application profile and the legacy standalone cache declared for this standby layout.</summary>
    internal static void Configure(IDistributedApplicationBuilder builder, AuthentikService service, IResourceBuilder<ContainerResource>[] writers, bool disposable)
    {
        var name = service.Id + "-cache";
        var cache = builder.AddContainer(name, "valkey/valkey", "8.1.11-alpine").WithImageRegistry("docker.io")
            .WithImageSHA256("2602ace2be6569bc2bbb06f873776516ab9089821525be34f4305c67eb9db02a")
            .WithArgs("--save", "60", "1", "--loglevel", "warning").WithEndpoint(targetPort: 6379, scheme: "tcp", name: "cache")
            .PublishAsDockerComposeService((_, node) =>
            {
                node.Profiles.Add("app");
                node.Ports.Clear();
                node.Restart = "unless-stopped";
                node.StopGracePeriod = "30s";
                node.Volumes.Add(SiteComposition.Bind(service.StorageRoot + "/redis", "/data"));
                node.Healthcheck = new Healthcheck { Test = ["CMD-SHELL", "valkey-cli ping | grep -Fxq PONG"], Interval = "10s", Timeout = "5s", Retries = 5, StartPeriod = "0s" };
            });
        if (builder.ExecutionContext.IsRunMode && !disposable)
        {
            cache.WithBindMount(service.StorageRoot + "/redis", "/data");
        }

        foreach (var writer in writers)
        {
            writer.WaitFor(cache).WithEnvironment("AUTHENTIK_REDIS__HOST", cache.GetEndpoint("cache").Property(EndpointProperty.Host))
                .PublishAsDockerComposeService((_, node) =>
                {
                    node.Profiles.Add("app");
                    node.DependsOn[name] = new ServiceDependency { Condition = "service_healthy" };
                });
        }
    }
}
