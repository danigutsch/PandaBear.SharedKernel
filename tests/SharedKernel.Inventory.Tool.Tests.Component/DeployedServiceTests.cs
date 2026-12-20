using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins what the deployment pipeline expects of each kind of service.</summary>
public sealed class DeployedServiceTests
{
    [Theory]
    [InlineData("postgres", "/var/lib/postgresql=/srv/store:rw")]
    [InlineData("forgejo", "/etc/gitea=/srv/forge/config:rw /var/lib/gitea=/srv/forge/data:rw 3000/tcp=8181")]
    [InlineData("forgejo-ssh", "/etc/gitea=/srv/forge/config:rw /var/lib/gitea=/srv/forge/data:rw 2222/tcp=2022 3000/tcp=8181")]
    [InlineData("syncthing", "/var/syncthing=/srv/sync:rw 22000/tcp=22081")]
    [InlineData("rest-server", "/data=/srv/rest:rw 8000/tcp=8100")]
    [InlineData("victoria-logs", "/victoria-logs-data=/srv/logs:rw")]
    public void Each_kind_owns_its_exact_mounts_and_sockets(string kind, string expected)
    {
        // Act
        var service = DeployedService.From(DeployedServiceSamples.Declared(kind));

        // Assert
        DeployedServiceSamples.Describe(service, service.Id).ShouldBe(expected);
    }

    [Fact]
    public void Published_configuration_is_mounted_read_only()
    {
        // Arrange
        var metrics = DeployedService.From(DeployedServiceSamples.Declared("victoria-metrics"));
        var identity = DeployedService.From(DeployedServiceSamples.Identity);
        var scrape = DeployedServiceSamples.Host.Management!.StateRoot + "/" + MetricsScrapeFiles.PublishedDirectory(DeployedServiceSamples.Scrape);

        // Act
        var blueprints = DeployedServiceSamples.Host.Management.StateRoot + "/" + AuthentikBlueprintFiles.PublishedDirectory(DeployedServiceSamples.Identity) + "/blueprints";
        var storage = "/blueprints/local=" + blueprints + ":ro /certs=/srv/identity/certs:ro /data=/srv/identity/data:rw /templates=/srv/identity/templates:rw";

        // Assert
        DeployedServiceSamples.Describe(metrics, "metrics").ShouldBe($"/etc/prometheus/scrape.yml={scrape}/scrape.yml:ro /etc/victoriametrics/targets={scrape}/targets:ro /victoria-metrics-data=/srv/metrics:rw 8428/tcp=8428");
        DeployedServiceSamples.Describe(identity, "identity").ShouldBe(storage + " 9000/tcp=9000");
        DeployedServiceSamples.Describe(identity, "identity-worker").ShouldBe(storage);
    }

    [Theory]
    [InlineData("postgres", "store", "store", "repos", "healthy", null, false, false)]
    [InlineData("forgejo", "forge", null, "-", "healthy", null, false, false)]
    [InlineData("authentik", "identity identity-worker", null, "-", "healthy", null, false, true)]
    [InlineData("syncthing", "sync", null, "-", "healthy", "1000:1000", true, false)]
    [InlineData("rest-server", "rest", null, "-", "healthy", null, false, false)]
    [InlineData("victoria-metrics", "metrics", null, "-", "healthy", null, false, false)]
    [InlineData("victoria-logs", "logs", null, "-", "", null, false, true)]
    public void Each_kind_names_its_processes_and_how_they_are_checked(string kind, string processes, string? database, string databaseName, string health, string? user, bool recreated, bool protectedRead)
    {
        // Act
        var service = DeployedService.From(DeployedServiceSamples.Declared(kind));

        // Assert
        service.StorageKind.ShouldBe(kind);
        string.Join(' ', service.Processes).ShouldBe(processes);
        service.DatabaseProcess.ShouldBe(database);
        service.DatabaseName.ShouldBe(databaseName);
        service.Health.ShouldBe(health);
        service.User.ShouldBe(user);
        service.RecreatesWhenUnready.ShouldBe(recreated);
        service.HasProtectedRead.ShouldBe(protectedRead);
        service.ExternalStorage.ShouldBeEmpty();
    }

    [Fact]
    public void A_standby_identity_leaves_only_its_pinned_replica_running()
    {
        // Arrange
        var standby = DeployedServiceSamples.Identity with { StandbySystemIdentifier = "123456789" };
        InventoryService[] services = [DeployedServiceSamples.Declared("postgres"), standby];

        // Act, Assert
        DeployedService.Active(services).ShouldHaveSingleItem().Id.ShouldBe("store");
        ServiceGuest.Layout(services).ShouldBe(["store", "standby:123456789", "/srv/store", "repos"]);
    }

    [Fact]
    public void A_service_outside_the_pipeline_is_refused()
    {
        // Arrange
        var retained = new RetainedSyncthingService("archive", "host", "/srv/native", "/srv/content", "/shared", "previous-device",
            "operator/config.xml", new string('A', 64), new("web", 8384), "operator", "web", 22000, []);

        // Act
        Action act = () => DeployedService.From(retained);

        // Assert
        act.ShouldThrow<ArgumentException>().Message.ShouldContain("no native deployment", StringComparison.Ordinal);
    }
}
