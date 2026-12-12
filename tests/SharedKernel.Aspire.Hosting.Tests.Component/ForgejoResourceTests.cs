using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Checks the shape and exposure of a Forgejo service under Aspire.</summary>
public sealed class ForgejoResourceTests
{
    [Fact]
    public void Adds_the_pinned_rootless_server_waiting_for_its_database()
    {
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("postgres").AddDatabase("git-db", "repositories");

        var forgejo = builder.AddForgejo("git", database);

        var image = forgejo.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        image.Registry.ShouldBe("codeberg.org");
        image.Image.ShouldBe("forgejo/forgejo");
        image.SHA256.ShouldBe("5ef02fbcf22beef56b8c844952ffad58cfe177b6f98e46e6abb5df90b88dc8d3");
        var endpoint = forgejo.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.TargetPort.ShouldBe(3000);
        endpoint.UriScheme.ShouldBe("http");
        forgejo.Resource.Database.ShouldBe(database.Resource);
        forgejo.Resource.Annotations.OfType<WaitAnnotation>().ShouldContain(wait => ReferenceEquals(wait.Resource, database.Resource));
        forgejo.Resource.Annotations.OfType<HealthCheckAnnotation>().ShouldHaveSingleItem().Key.ShouldBe("git_http_/api/healthz_200_check");
    }

    [Fact]
    public void Persists_both_configuration_and_repository_data_and_publishes_the_selected_ssh_port()
    {
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("pg").AddDatabase("repo");

        var forgejo = builder.AddForgejo("git", database)
            .WithDataVolumes("example-data", "example-config")
            .WithSshEndpoint("git.example", 4022);

        var volumes = forgejo.Resource.Annotations.OfType<ContainerMountAnnotation>().ToDictionary(mount => mount.Target, mount => mount.Source);
        volumes["/var/lib/gitea"].ShouldBe("example-data");
        volumes["/etc/gitea"].ShouldBe("example-config");
        var ssh = forgejo.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(endpoint => endpoint.Name == "ssh");
        ssh.Port.ShouldBe(4022);
        ssh.TargetPort.ShouldBe(2222);
    }

    [Fact]
    public void Refuses_overlapping_volumes_and_invalid_ssh_endpoints()
    {
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        Action sameVolume = () => forgejo.WithDataVolumes("storage", "storage");
        Action invalidHost = () => forgejo.WithSshEndpoint("invalid/host", 2222);
        Action lowPort = () => forgejo.WithSshEndpoint("git.example.test", 0);
        Action highPort = () => forgejo.WithSshEndpoint("git.example.test", 65536);

        sameVolume.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configVolume");
        invalidHost.ShouldThrow<ArgumentException>().ParamName.ShouldBe("host");
        lowPort.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("port");
        highPort.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("port");
    }
}
