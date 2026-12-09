using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Composes the independent web and background processes and their shared identity configuration.</summary>
internal static class AuthentikComposition
{
    private const string ImageDigest = "602227a86455d6772e3d16b7d852713c4f864f40df5df894abd1285bb53979a5";

    /// <summary>Places both application writers on the host that owns their dedicated database.</summary>
    internal static void AddForHost(IDistributedApplicationBuilder builder, IResourceBuilder<DockerComposeEnvironmentResource> environment, InventoryService[] services,
        Dictionary<string, IResourceBuilder<PostgresDatabaseResource>> databases, IReadOnlyList<InventoryAddress> addresses, bool disposable,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? files, string? runDirectory)
    {
        foreach (var service in services.OfType<AuthentikService>())
        {
            var database = databases[service.Database];
            var server = Writer(builder, service.Id, "server", service, database).WithHttpEndpoint(port: service.Http.Port, targetPort: 9000, name: "http")
                .WithHttpHealthCheck("/-/health/ready/", endpointName: "http");
            var worker = Writer(builder, service.Id + "-worker", "worker", service, database);
            server.PublishAsDockerComposeService((_, node) =>
            {
                node.Ports.Clear();
                node.Ports.Add(SiteComposition.PublishedEndpoint(addresses, service.Http.Network, service.Http.Port) + ":9000");
            });
            var credential = builder.AddParameter(service.Identity.SigningKey.Parameter, secret: true);
            server.WithEnvironment("AUTHENTIK_SECRET_KEY", credential);
            worker.WithEnvironment("AUTHENTIK_SECRET_KEY", credential);
            foreach (var binding in service.Identity.Bindings)
            {
                var value = builder.AddParameter(binding.Password.Parameter, secret: true);
                server.WithEnvironment(binding.Variable, value);
                worker.WithEnvironment(binding.Variable, value);
            }

            var writers = new[] { server, worker };
            AuthentikFiles.Configure(environment, writers, service, files![service.Id], disposable, runDirectory);
            if (service.StandbySystemIdentifier is { } system)
            {
                AuthentikStandby.GuardDatabase(builder.CreateResourceBuilder(database.Resource.Parent), system);
                AuthentikStandby.Configure(builder, service, writers, disposable);
            }
        }
    }

    private static IResourceBuilder<ContainerResource> Writer(IDistributedApplicationBuilder builder, string name, string command, AuthentikService service,
        IResourceBuilder<PostgresDatabaseResource> database)
    {
        var postgres = database.Resource.Parent;
        return builder.AddContainer(name, "goauthentik/server", "2026.8.5").WithImageRegistry("ghcr.io").WithImageSHA256(ImageDigest).WithArgs(command)
            .WaitFor(database).WithEnvironment(context =>
            {
                var env = context.EnvironmentVariables;
                env["AUTHENTIK_POSTGRESQL__HOST"] = postgres.Host;
                env["AUTHENTIK_POSTGRESQL__PORT"] = postgres.Port;
                env["AUTHENTIK_POSTGRESQL__NAME"] = database.Resource.DatabaseName;
                env["AUTHENTIK_POSTGRESQL__USER"] = postgres.UserNameReference;
                env["AUTHENTIK_POSTGRESQL__PASSWORD"] = postgres.PasswordParameter;
                env["AUTHENTIK_WEB__BASE_URL"] = service.ExternalUrl.AbsoluteUri;
                env["AUTHENTIK_DISABLE_STARTUP_ANALYTICS"] = "true";
                env["AUTHENTIK_ERROR_REPORTING__ENABLED"] = "false";
                env["AK_ADMIN_EMAIL"] = service.Identity.AdminEmail;
            }).PublishAsDockerComposeService((_, node) =>
            {
                node.Restart = "unless-stopped";
                node.StopGracePeriod = "30s";
                node.DependsOn[service.Database] = new ServiceDependency { Condition = "service_healthy" };
                node.Healthcheck = new Healthcheck { Test = ["CMD", "ak", "healthcheck"], Interval = "15s", Timeout = "8s", Retries = 8, StartPeriod = "120s" };
            });
    }
}
