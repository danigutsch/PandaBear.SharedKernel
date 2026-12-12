using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the controller access contract through the site YAML reader.</summary>
public sealed class ManagementAccessTests
{
    private const string Site = """
        schemaVersion: 1
        networks: [{id: transport}]
        roles: []
        hosts:
          - id: guest
            roles: []
            addresses: [{network: transport, value: '192.0.2.18'}]
            hardwareFacts: {}
            management:
              project: test-deployment
              network: transport
              port: 2922
              user: owner
              knownHostsFile: trust/guest.host
              identityEnvironment: GUEST_LOGIN_IDENTITY
              stagingRoot: /home/owner/staging
              stateRoot: /var/lib/site-deployment
        """;

    [Fact]
    public void Reads_an_independently_pinned_management_endpoint()
    {
        // Act
        var result = InventoryYamlReader.Read(Site);

        // Assert
        var host = result.ShouldBeSuccess().Hosts.ShouldHaveSingleItem();
        var access = host.Management.ShouldNotBeNull();
        access.Project.ShouldBe("test-deployment");
        access.Ssh.Port.ShouldBe(2922);
        access.Ssh.IdentityEnvironment.ShouldBe("GUEST_LOGIN_IDENTITY");
    }

    [Theory]
    [InlineData("network: transport\n      port", "network: missing\n      port")]
    [InlineData("test-deployment", "../other")]
    [InlineData("port: 2922", "port: 0")]
    [InlineData("user: owner", "user: '-p'")]
    [InlineData("trust/guest.host", "../other/known_hosts")]
    [InlineData("GUEST_LOGIN_IDENTITY", "login identity contents")]
    [InlineData("/home/owner/staging", "/var/lib/site-deployment/staging")]
    [InlineData("/var/lib/site-deployment", "/")]
    [InlineData("/var/lib/site-deployment", "/srv/../etc")]
    public void Refuses_ambiguous_endpoints_and_overlapping_state(string before, string after)
    {
        // Arrange
        var invalid = Site.Replace(before, after, StringComparison.Ordinal);

        // Act
        var result = InventoryYamlReader.Read(invalid);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }
}
