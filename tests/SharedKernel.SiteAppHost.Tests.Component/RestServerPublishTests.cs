using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the native publisher for a multi-account restic REST backend.</summary>
public sealed class RestServerPublishTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Internal_endpoint_has_no_published_port_and_local_storage_follows_the_disposable_switch(bool disposable)
    {
        // Act
        var parsed = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "rest-server.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = parsed.ShouldBeSuccess();
        var service = ((RestServerService)site.Services.ShouldHaveSingleItem()) with { Http = null };
        var inventory = site with { Services = [service] };
        var local = DistributedApplication.CreateBuilder([]);

        SiteComposition.Add(local, inventory, service.Host, disposable);

        var container = local.Resources.OfType<ContainerResource>().ShouldHaveSingleItem();
        var mounts = container.Annotations.OfType<ContainerMountAnnotation>().Select(volume => volume.Source).ToArray();
        mounts.ShouldBe(disposable ? [] : [service.StorageRoot]);
        local.Resources.OfType<ParameterResource>().Where(parameter => parameter.Secret).Select(parameter => parameter.Name).ToArray().ShouldBe(["archivist-verifier", "laptop-verifier"]);

        var publish = DistributedApplication.CreateBuilder(new DistributedApplicationOptions { Args = ["--publisher", "manifest", "--output-path", "manifest.json"] });
        SiteComposition.Add(publish, inventory, service.Host, disposable);
        var environment = publish.Resources.OfType<DockerComposeEnvironmentResource>().ShouldHaveSingleItem();
        var server = publish.Resources.OfType<ContainerResource>().ShouldHaveSingleItem();
        var native = new Service { Name = server.Name };
        var customization = server.Annotations.OfType<DockerComposeServiceCustomizationAnnotation>().ShouldHaveSingleItem();
        customization.Configure(new DockerComposeServiceResource(server.Name, server, environment), native);
        native.Ports.ShouldBeEmpty();
        native.Volumes.ShouldHaveSingleItem().Source.ShouldBe(service.StorageRoot);
    }

    [Fact]
    public async Task Publishes_private_append_only_repositories_using_separate_verifier_parameters()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "rest-server.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-hazel"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("docker.io/restic/rest-server@sha256:", StringComparison.Ordinal);
        compose.ShouldContain("192.0.2.67:8342:8000", StringComparison.Ordinal);
        compose.ShouldContain("/srv/hazel/archives", StringComparison.Ordinal);
        compose.ShouldContain("--private-repos", StringComparison.Ordinal);
        compose.ShouldContain("--append-only", StringComparison.Ordinal);
        compose.ShouldContain("${ARCHIVIST_VERIFIER}", StringComparison.Ordinal);
        compose.ShouldContain("${LAPTOP_VERIFIER}", StringComparison.Ordinal);
        compose.ShouldNotContain("--no-auth", StringComparison.Ordinal);
        var parsed = await InventoryYamlReader.ReadFile(site, TestContext.Current.CancellationToken);
        var inventory = parsed.ShouldBeSuccess();
        var service = (RestServerService)inventory.Services.ShouldHaveSingleItem();
        InventoryComposeInspector.Images(inventory, service.Host, compose).ShouldBeSuccess().Keys.ShouldContain(service.Id);
        service.Credentials.Select(item => item.Parameter).ToArray().ShouldBe(["archivist-verifier", "laptop-verifier"]);
    }
}
