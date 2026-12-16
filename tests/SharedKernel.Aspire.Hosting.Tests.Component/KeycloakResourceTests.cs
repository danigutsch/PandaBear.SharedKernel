using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the local Keycloak container resource builder: image, realm import, bootstrap administrator, health check and argument validation.</summary>
public sealed class KeycloakResourceTests
{
    [Fact]
    public async Task AddKeycloak_adds_a_pinned_container_that_imports_the_realm_directory_read_only()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var realms = Path.Combine(Path.GetTempPath(), "realms");

        // Act
        var keycloak = builder.AddKeycloak("identity", "my-realm", realms);
        var configuration = await ExecutionConfigurationBuilder
            .Create(keycloak.Resource)
            .WithArgumentsConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                NullLogger.Instance,
                TestContext.Current.CancellationToken);

        // Assert
        var image = keycloak.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        var mount = keycloak.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem();
        var endpoint = keycloak.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        image.Registry.ShouldBe("quay.io");
        image.Image.ShouldBe("keycloak/keycloak");
        image.SHA256.ShouldBe("2eb3cd316835c990e69e26ade292ffa78f6fb0db7d5fc6377463c162e1979ac0");
        mount.Source.ShouldBe(realms);
        mount.Target.ShouldBe("/opt/keycloak/data/import");
        mount.IsReadOnly.ShouldBeTrue();
        endpoint.Name.ShouldBe("http");
        endpoint.TargetPort.ShouldBe(8080);
        endpoint.IsExternal.ShouldBeTrue();
        keycloak.Resource.Annotations.OfType<HealthCheckAnnotation>().ShouldHaveSingleItem().Key
            .ShouldBe("identity_http_/realms/my-realm/.well-known/openid-configuration_200_check");
        configuration.ArgumentsWithUnprocessed.Select(argument => argument.Processed).ToArray().ShouldBe(["start-dev", "--import-realm"]);
    }

    [Fact]
    public async Task AddKeycloak_generates_the_bootstrap_administrator_password_as_a_secret_parameter()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var keycloak = builder.AddKeycloak("identity", "my-realm", Path.GetTempPath());
        var variables = await EnvironmentVariables.Of(keycloak.Resource);

        // Assert
        keycloak.Resource.AdminPasswordParameter.Name.ShouldBe("identity-admin-password");
        keycloak.Resource.AdminPasswordParameter.Secret.ShouldBeTrue();
        variables["KC_BOOTSTRAP_ADMIN_USERNAME"].ShouldBe("admin");
        variables.Keys.ShouldContain("KC_BOOTSTRAP_ADMIN_PASSWORD");
    }

    [Theory]
    [InlineData("", "directory")]
    [InlineData("my realm", "directory")]
    [InlineData("my/realm", "directory")]
    [InlineData("realm", "")]
    public void AddKeycloak_refuses_a_blank_directory_or_a_realm_that_is_not_a_path_segment(string realm, string directory)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var add = () => builder.AddKeycloak("identity", realm, directory);

        // Assert
        add.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Authority_is_the_issuer_address_of_the_realm()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var keycloak = builder.AddKeycloak("identity", "my-realm", Path.GetTempPath());

        // Act
        var authority = keycloak.Resource.Authority.ValueExpression;

        // Assert
        authority.ShouldBe("{identity.bindings.http.url}/realms/my-realm");
    }
}
