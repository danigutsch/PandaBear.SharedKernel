using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Compares the configured hosts, credentials, endpoints, dependencies and data directories for two sites.</summary>
public sealed class SiteCompositionTests
{
    [Fact]
    public async Task Publishes_only_resources_placed_on_the_selected_host()
    {
        // Act
        var alphaResult = await InventoryYamlReader.ReadFile(Path.Combine(AppContext.BaseDirectory, "Sites", "alpha.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var alpha = alphaResult.ShouldBeSuccess();
        var bravoResult = await InventoryYamlReader.ReadFile(Path.Combine(AppContext.BaseDirectory, "Sites", "bravo.yaml"), TestContext.Current.CancellationToken);
        var bravo = bravoResult.ShouldBeSuccess();
        var site = alpha with
        {
            Hosts = [.. alpha.Hosts, .. bravo.Hosts],
            Networks = [.. alpha.Networks, .. bravo.Networks],
            Services = [.. alpha.Services, .. bravo.Services]
        };
        var builder = DistributedApplication.CreateBuilder([]);

        SiteComposition.Add(builder, site, "lab-jasper", disposable: true);

        builder.Resources.OfType<PostgresServerResource>().ShouldHaveSingleItem().Name.ShouldBe("bravo-database");
        builder.Resources.OfType<ForgejoResource>().ShouldHaveSingleItem().Name.ShouldBe("bravo-forge");
        builder.Resources.OfType<ParameterResource>().ShouldHaveSingleItem().Name.ShouldBe("bravo-db-password");
    }

    [Fact]
    public async Task A_local_forge_without_a_public_address_advertises_its_own_endpoint()
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, "Sites", "bravo.yaml");
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        SiteComposition.Add(builder, result.ShouldBeSuccess(), "lab-jasper", disposable: true);

        // Assert
        var forgejo = builder.Resources.OfType<ForgejoResource>().ShouldHaveSingleItem();
        var variables = new Dictionary<string, object>();
        var context = new EnvironmentCallbackContext(builder.ExecutionContext, forgejo, variables, TestContext.Current.CancellationToken);
        foreach (var annotation in forgejo.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        variables["FORGEJO__server__ROOT_URL"].ShouldBeOfType<EndpointReference>().EndpointName.ShouldBe("http");
    }

    [Theory]
    [InlineData("alpha", "lab-beryl", "/srv/alpha", "192.0.2.61", 6181)]
    [InlineData("bravo", "lab-jasper", "/var/lib/bravo", "198.51.100.72", 7282)]
    public async Task Composes_placement_and_storage_from_the_site(string lab, string host, string root, string address, int port)
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, "Sites", lab + ".yaml");

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        var inventory = result.ShouldBeSuccess();
        var builder = DistributedApplication.CreateBuilder([]);

        SiteComposition.Add(builder, inventory, host, disposable: false);

        var forgejo = builder.Resources.OfType<ForgejoResource>().ShouldHaveSingleItem();
        var server = builder.Resources.OfType<PostgresServerResource>().ShouldHaveSingleItem();
        forgejo.Name.ShouldBe(lab + "-forge");
        forgejo.Database.Parent.ShouldBe(server);
        forgejo.Database.DatabaseName.ShouldBe(lab + "_repos");
        server.PasswordParameter.Name.ShouldBe(lab + "-db-password");
        server.PasswordParameter.Secret.ShouldBeTrue();
        forgejo.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(e => e.Name == "http").Port.ShouldBe(port);
        server.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem().Source.ShouldBe(root + "/postgres");
        var mounts = forgejo.Annotations.OfType<ContainerMountAnnotation>().Select(volume => volume.Source).ToArray();
        mounts.ShouldBe([root + "/repos/data", root + "/repos/config"]);

        var publish = DistributedApplication.CreateBuilder(new DistributedApplicationOptions { Args = ["--publisher", "manifest", "--output-path", "manifest.json"] });
        SiteComposition.Add(publish, inventory, host, disposable: false);
        var publishedServerResource = publish.Resources.OfType<PostgresServerResource>().ShouldHaveSingleItem();
        var publishedForgejoResource = publish.Resources.OfType<ForgejoResource>().ShouldHaveSingleItem();
        var environment = publish.Resources.OfType<DockerComposeEnvironmentResource>().ShouldHaveSingleItem();
        var publishedDatabase = new Service { Name = server.Name };
        var publisher = publishedServerResource.Annotations.OfType<DockerComposeServiceCustomizationAnnotation>().ShouldHaveSingleItem();
        publisher.Configure(new DockerComposeServiceResource(server.Name, publishedServerResource, environment), publishedDatabase);
        publishedDatabase.Restart.ShouldBe("unless-stopped");
        publishedDatabase.Ports.ShouldBeEmpty();
        publishedDatabase.Volumes.ShouldHaveSingleItem().Source.ShouldBe(root + "/postgres");
        var publishedForgejo = new Service { Name = forgejo.Name };
        publishedForgejo.DependsOn[server.Name] = new ServiceDependency { Condition = "service_started" };
        var forgejoPublisher = publishedForgejoResource.Annotations.OfType<DockerComposeServiceCustomizationAnnotation>().ShouldHaveSingleItem();
        forgejoPublisher.Configure(new DockerComposeServiceResource(forgejo.Name, publishedForgejoResource, environment), publishedForgejo);
        var expectedPorts = lab == "alpha"
            ? new[] { FormattableString.Invariant($"{address}:{port}:3000"), $"{address}:6122:2222" }
            : [FormattableString.Invariant($"{address}:{port}:3000")];
        publishedForgejo.Restart.ShouldBe("unless-stopped");
        publishedForgejo.Ports.ToArray().ShouldBe(expectedPorts);
        var variables = new Dictionary<string, object>();
        var context = new EnvironmentCallbackContext(publish.ExecutionContext, publishedForgejoResource, variables, TestContext.Current.CancellationToken);
        foreach (var annotation in publishedForgejoResource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        variables["FORGEJO__server__ROOT_URL"].ShouldBe(lab == "alpha" ? "https://git.alpha.example/" : FormattableString.Invariant($"http://{address}:{port}/"));
        publishedForgejo.DependsOn[server.Name].Condition.ShouldBe("service_healthy");
        publishedForgejo.Volumes.Select(volume => volume.Source).ToArray().ShouldBe(mounts);
    }
}
