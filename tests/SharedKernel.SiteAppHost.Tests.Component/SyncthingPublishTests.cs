using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the native publisher for an isolated file synchronization peer.</summary>
public sealed class SyncthingPublishTests
{
    [Fact]
    public async Task Publishes_only_the_transfer_listener_and_sites_declared_shares()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "amber"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("docker.io/syncthing/syncthing@sha256:2b71da7c0d0a91a6ae5285ad079226fecc0a365d08b27720e1f7037b018f7546", StringComparison.Ordinal);
        compose.ShouldContain("192.0.2.41:22141:22000", StringComparison.Ordinal);
        compose.ShouldNotContain(":8384:8384", StringComparison.Ordinal);
        compose.ShouldContain("/srv/amber/synchronization", StringComparison.Ordinal);
        compose.ShouldContain("tcp://198.51.100.59:22159", StringComparison.Ordinal);
        compose.ShouldContain("2C6GTTU-OERDITB-PWNX5Y6-7MWXYKS-MZW35FC-6IQL5JW-6Y4AK35-QNH2GAV", StringComparison.Ordinal);
        compose.ShouldContain("${AMBER_CERT}", StringComparison.Ordinal);
        compose.ShouldContain("${AMBER_KEY}", StringComparison.Ordinal);
        compose.ShouldNotContain("BEGIN PRIVATE KEY", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Run_mode_uses_only_the_selected_peers_storage(bool disposable)
    {
        // Arrange
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "syncthing.yaml");

        // Act
        var parsed = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var site = parsed.ShouldBeSuccess();
        var builder = DistributedApplication.CreateBuilder([]);

        SiteComposition.Add(builder, site, "amber", disposable);

        var peer = builder.Resources.OfType<ContainerResource>().ShouldHaveSingleItem();
        peer.Name.ShouldBe("amber-sync");
        var mounts = peer.Annotations.OfType<ContainerMountAnnotation>().ToArray();
        if (disposable)
        {
            mounts.ShouldBeEmpty();
        }
        else
        {
            var storage = mounts.ShouldHaveSingleItem();
            storage.Source.ShouldBe("/srv/amber/synchronization");
            storage.Target.ShouldBe("/var/syncthing");
        }

        var endpoint = peer.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.Name.ShouldBe("sync");
        endpoint.TargetPort.ShouldBe(22000);
    }
}
