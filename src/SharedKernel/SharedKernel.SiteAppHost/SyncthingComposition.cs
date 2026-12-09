using Aspire.Hosting;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost;

/// <summary>Adds pinned native peers and the site's private transfer listeners.</summary>
internal static class SyncthingComposition
{
    /// <summary>Adds every declared Syncthing resource placed on the selected host.</summary>
    internal static void AddForHost(IDistributedApplicationBuilder builder, IReadOnlyList<InventoryService> services,
        IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        foreach (var retained in services.OfType<RetainedSyncthingService>())
        {
            RetainedSyncthingComposition.Add(builder, retained, addresses);
        }

        foreach (var service in services.OfType<SyncthingService>())
        {
            var certificate = builder.AddParameter(service.Identity.Certificate.Parameter, secret: true);
            var key = builder.AddParameter(service.Identity.PrivateKey.Parameter, secret: true);
            var peer = builder.AddContainer(service.Id, "syncthing/syncthing", "2.1.7")
                .WithImageRegistry("docker.io").WithImageSHA256(SyncthingComposeProfile.ImageDigest)
                .WithEntrypoint("/bin/sh").WithArgs(SyncthingComposeProfile.Arguments(service.Identity.DeviceId, builder.ExecutionContext.IsPublishMode))
                .WithEnvironment("SITE_CERT", certificate).WithEnvironment("SITE_KEY", key)
                .WithEnvironment("SITE_CONFIGURATION", SyncthingConfiguration.Render(service))
                .WithEnvironment("STGUIADDRESS", string.Empty)
                .WithEndpoint(port: service.SyncPort, targetPort: 22000, name: "sync", scheme: "tcp", isProxied: false)
                .PublishAsDockerComposeService((_, container) =>
                {
                    container.User = "1000:1000";
                    container.Restart = "unless-stopped";
                    container.StopGracePeriod = "10s";
                    container.Ports.Clear();
                    container.Ports.Add(SiteComposition.PublishedEndpoint(addresses, service.SyncNetwork, service.SyncPort) + ":22000");
                    container.Volumes.Add(SiteComposition.Bind(service.StorageRoot, "/var/syncthing"));
                    container.Healthcheck = new Healthcheck
                    {
                        Test = ["CMD", "curl", "-fsS", "--max-time", "2", "http://127.0.0.1:8384/rest/noauth/health"],
                        Interval = "10s",
                        Timeout = "5s",
                        Retries = 5,
                        StartPeriod = "5s"
                    };
                });
            if (builder.ExecutionContext.IsRunMode)
            {
                peer.WithContainerRuntimeArgs("--user", "1000:1000", "--health-cmd", "curl -fsS --max-time 2 http://127.0.0.1:8384/rest/noauth/health",
                    "--health-interval=10s", "--health-timeout=5s", "--health-retries=5", "--health-start-period=5s");
                if (disposable)
                {
                    peer.WithContainerRuntimeArgs("--tmpfs", "/var/syncthing:uid=1000,gid=1000,mode=0700");
                }
                else
                {
                    peer.WithBindMount(service.StorageRoot, "/var/syncthing");
                }
            }
        }
    }
}
