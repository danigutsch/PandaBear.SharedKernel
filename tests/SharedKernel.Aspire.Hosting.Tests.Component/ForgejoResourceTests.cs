#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Checks the shape and exposure of a Forgejo service under Aspire.</summary>
public sealed class ForgejoResourceTests
{
    [Fact]
    public void Adds_the_pinned_rootless_server_waiting_for_its_database()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("postgres").AddDatabase("git-db", "repositories");

        var forgejo = builder.AddForgejo("git", database);

        // Act
        var image = forgejo.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();

        // Assert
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
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("pg").AddDatabase("repo");

        var forgejo = builder.AddForgejo("git", database)
            .WithDataVolumes("example-data", "example-config")
            .WithSshEndpoint("git.example", 4022);

        // Act
        var volumes = forgejo.Resource.Annotations.OfType<ContainerMountAnnotation>().ToDictionary(mount => mount.Target, mount => mount.Source);

        // Assert
        volumes["/var/lib/gitea"].ShouldBe("example-data");
        volumes["/etc/gitea"].ShouldBe("example-config");
        var ssh = forgejo.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(endpoint => endpoint.Name == "ssh");
        ssh.Port.ShouldBe(4022);
        ssh.TargetPort.ShouldBe(2222);
    }

    [Fact]
    public void Refuses_overlapping_volumes_and_invalid_ssh_endpoints()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        Action sameVolume = () => forgejo.WithDataVolumes("storage", "storage");
        Action invalidHost = () => forgejo.WithSshEndpoint("invalid/host", 2222);
        Action lowPort = () => forgejo.WithSshEndpoint("git.example.test", 0);
        Action highPort = () => forgejo.WithSshEndpoint("git.example.test", 65536);

        // Act, Assert
        sameVolume.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configVolume");
        invalidHost.ShouldThrow<ArgumentException>().ParamName.ShouldBe("host");
        lowPort.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("port");
        highPort.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("port");
    }

    [Theory]
    [InlineData(true, "https")]
    [InlineData(false, "http")]
    public async Task A_local_run_serves_https_when_the_machine_has_a_trusted_certificate(bool trusted, string scheme)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        builder.Services.AddSingleton<IDeveloperCertificateService>(new TestDeveloperCertificates(trusted));
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        // Act
        await using var run = await AppHostRun.Start(builder, TestContext.Current.CancellationToken);

        // Assert
        var endpoint = forgejo.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.Name.ShouldBe("http");
        endpoint.UriScheme.ShouldBe(scheme);
        endpoint.TargetPort.ShouldBe(3000);
    }

    [Fact]
    public async Task The_server_reads_the_certificate_and_key_that_aspire_places_in_the_container()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        // Act
        var variables = await HttpsCertificateModel.EvaluateEnvironment(forgejo.Resource, password: null, TestContext.Current.CancellationToken);

        // Assert
        variables["FORGEJO__server__PROTOCOL"].ShouldBe("https");
        variables["FORGEJO__server__CERT_FILE"].ShouldBeOfType<ReferenceExpression>().Format.ShouldBe("/certs/example.crt");
        variables["FORGEJO__server__KEY_FILE"].ShouldBeOfType<ReferenceExpression>().Format.ShouldBe("/certs/example.key");
    }

    [Fact]
    public async Task A_key_with_a_password_is_refused_because_the_server_cannot_open_it()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));
        var password = builder.AddParameter("key-password", "example", secret: true);

        // Act
        var error = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await HttpsCertificateModel.EvaluateEnvironment(forgejo.Resource, password.Resource, TestContext.Current.CancellationToken));

        // Assert
        error.Message.ShouldContain("git", StringComparison.Ordinal);
        error.Message.ShouldContain("password", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_local_run_advertises_the_address_that_clients_on_this_machine_use()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));
        AllocatedEndpoints.Allocate(forgejo.Resource, "http", 4300);

        // Act
        var variables = await AppHostModel.EvaluateEnvironment(forgejo.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        variables["FORGEJO__server__PROTOCOL"].ShouldBe("http");
        var advertised = variables["FORGEJO__server__ROOT_URL"].ShouldBeOfType<EndpointReference>();
        advertised.Url.ShouldBe("http://localhost:4300");
        advertised.ContextNetworkID.ShouldBe(KnownNetworkIdentifiers.LocalhostNetwork);
    }

    [Fact]
    public async Task A_publish_leaves_the_protocol_and_public_address_to_the_caller()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        builder.Services.AddSingleton<IDeveloperCertificateService>(new TestDeveloperCertificates(useForHttps: true));
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"));

        // Act
        await using var run = await AppHostRun.Start(builder, TestContext.Current.CancellationToken);
        var variables = await AppHostModel.EvaluateEnvironment(forgejo.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        variables.ContainsKey("FORGEJO__server__PROTOCOL").ShouldBeFalse();
        variables.ContainsKey("FORGEJO__server__ROOT_URL").ShouldBeFalse();
        forgejo.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem().UriScheme.ShouldBe("http");
    }
}
