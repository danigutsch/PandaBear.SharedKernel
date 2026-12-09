using Aspire.Hosting;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost;

/// <summary>Publishes the independently activated peer without generating any replacement identity or filesystem.</summary>
internal static class RetainedSyncthingComposition
{
    /// <summary>Verifies private configuration snapshots before constructing the published models.</summary>
    internal static async Task<bool> Verify(IEnumerable<InventoryService> placed, string siteRoot, bool running)
    {
        foreach (var service in placed.OfType<RetainedSyncthingService>())
        {
            if (running)
            {
                await Console.Error.WriteLineAsync("Publish the retained Syncthing profile and activate it after fencing the previous writer.").ConfigureAwait(false);
                return false;
            }

            var verified = await RetainedSyncthingConfiguration.Verify(siteRoot, service, CancellationToken.None).ConfigureAwait(false);
            if (verified.IsFailure)
            {
                await Console.Error.WriteLineAsync(verified.ErrorDetails!.Detail).ConfigureAwait(false);
                return false;
            }
        }

        return true;
    }

    /// <summary>Registers a dormant Compose resource on the selected site interfaces.</summary>
    internal static void Add(IDistributedApplicationBuilder builder, RetainedSyncthingService service, IReadOnlyList<InventoryAddress> addresses)
    {
        builder.AddContainer(service.Id, "syncthing/syncthing", "2.1.7").WithImageRegistry("docker.io").WithImageSHA256(SyncthingComposeProfile.ImageDigest)
            .WithEntrypoint("/bin/sh").WithArgs(RetainedSyncthingProfile.Arguments(service, compose: true))
            .WithEnvironment("STGUIADDRESS", "0.0.0.0:8384")
            .PublishAsDockerComposeService((_, node) =>
            {
                var sync = SiteComposition.PublishedEndpoint(addresses, service.SyncNetwork, service.SyncPort);
                node.Profiles.Add("app");
                node.User = "1000:1000";
                node.Restart = "unless-stopped";
                node.StopGracePeriod = "10s";
                node.Ports.Add(SiteComposition.PublishedEndpoint(addresses, service.Gui.Network, service.Gui.Port) + ":8384/tcp");
                node.Ports.Add(sync + ":22000/tcp");
                node.Ports.Add(sync + ":22000/udp");
                node.Volumes.Add(SiteComposition.Bind(service.StorageRoot, "/var/syncthing"));
                node.Volumes.Add(SiteComposition.Bind(service.ContentRoot, service.ContentTarget));
                node.Healthcheck = new Healthcheck
                {
                    Test = ["CMD", "curl", "-fsS", "--max-time", "2", "http://127.0.0.1:8384/rest/noauth/health"],
                    Interval = "10s",
                    Timeout = "5s",
                    Retries = 5,
                    StartPeriod = "5s"
                };
            });
    }
}
