using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost;

/// <summary>Projects a site's authenticated append-only backup target into the Aspire and native Compose models.</summary>
internal static class RestServerComposition
{
    /// <summary>Adds the site's authenticated backup endpoints placed on the selected host.</summary>
    internal static void AddForHost(IDistributedApplicationBuilder builder, IEnumerable<InventoryService> services, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        foreach (var service in services.OfType<RestServerService>())
        {
            Add(builder, service, addresses, disposable);
        }
    }

    private static void Add(IDistributedApplicationBuilder builder, RestServerService service, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        var server = builder.AddContainer(service.Id, "restic/rest-server", "0.14.0").WithImageRegistry("docker.io")
            .WithImageSHA256(RestServerComposeProfile.ImageDigest)
            .WithEntrypoint("/bin/sh").WithArgs(RestServerComposeProfile.Arguments(service, compose: builder.ExecutionContext.IsPublishMode))
            .WithHttpEndpoint(port: service.Http?.Port, targetPort: 8000, name: "http")
            .WithHttpHealthCheck("/", statusCode: 401, endpointName: "http");
        var index = 0;
        foreach (var account in service.Accounts.OrderBy(account => account.Username, StringComparer.Ordinal))
        {
            var verifier = builder.AddParameter(account.Hash.Parameter, secret: true);
            server.WithEnvironment(RestServerComposeProfile.EnvironmentName(index++), verifier);
        }

        server.PublishAsDockerComposeService((_, container) =>
        {
            container.Restart = "unless-stopped";
            container.StopGracePeriod = "10s";
            container.Ports.Clear();
            if (service.Http is { } http)
            {
                var endpoint = SiteComposition.PublishedEndpoint(addresses, http.Network, http.Port);
                container.Ports.Add(string.Create(CultureInfo.InvariantCulture, $"{endpoint}:8000"));
            }

            container.Volumes.Add(SiteComposition.Bind(service.StorageRoot, "/data"));
            container.Healthcheck = new Healthcheck
            {
                Test = ["CMD-SHELL", RestServerComposeProfile.Challenge],
                Interval = "15s",
                Timeout = "5s",
                Retries = 4,
                StartPeriod = "0s"
            };
        });
        if (!disposable && builder.ExecutionContext.IsRunMode)
        {
            server.WithBindMount(service.StorageRoot, "/data");
        }
    }
}
