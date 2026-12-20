using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Validates controller access and isolation of the management directories through the site model.</summary>
public sealed class ManagementValidationTests
{
    private static readonly ManagementSsh Access = new("example-net", 22, "ops-1.a_b", "trust/guest.pub", "SITE_1_KEY");
    private static readonly HostManagement Management = new(Access, "lab_1-a", "/var/tmp/stage_1.a", "/srv/site-state");

    [Fact]
    public void Allows_distinct_guest_paths_with_a_common_prefix()
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management with { StateRoot = Management.StagingRoot + "-state" });

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("missing", 22)]
    [InlineData("example-net", 0)]
    [InlineData("example-net", 65536)]
    public void Checks_the_controller_network_and_port(string network, int port)
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management with { Ssh = Access with { Network = network, Port = port } });

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].management"]);
    }

    [Theory]
    [InlineData("", "../pin", "")]
    [InlineData("-option", "/pin", "1LOW")]
    [InlineData("two words", "trust/pin\nline", "KEY=other")]
    public void Reports_each_invalid_login_reference(string user, string pin, string variable)
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management with { Ssh = Access with { User = user, KnownHostsFile = pin, IdentityEnvironment = variable } });

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].management.user", "hosts[0].management.knownHostsFile", "hosts[0].management.identityEnvironment"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("_site")]
    [InlineData("Upper")]
    [InlineData("invalid.project")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789abcdefghijklmnopqrstuvwxyz01")]
    public void Rejects_ambiguous_or_overlength_compose_projects(string project)
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management with { Project = project });

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].management.project"]);
    }

    [Theory]
    [InlineData("var/tmp", "/state")]
    [InlineData("/tmp/stage", "state")]
    [InlineData("/tmp//stage", "/state")]
    [InlineData("/tmp/./stage", "/state")]
    [InlineData("/tmp/../stage", "/state")]
    [InlineData("/tmp/$stage", "/state")]
    [InlineData("/work", "/work")]
    [InlineData("/work/stage", "/work")]
    [InlineData("/work", "/work/state")]
    public void Rejects_nonliteral_and_overlapping_guest_directories(string stage, string state)
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management with { StagingRoot = stage, StateRoot = state });

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].management"]);
    }

    [Theory]
    [InlineData("/var/tmp/stage_1.a/data")]
    [InlineData("/srv")]
    [InlineData("/srv/site-state")]
    public void Rejects_management_paths_overlapping_service_data_on_the_selected_host(string storage)
    {
        // Arrange
        var site = InventoryFixture.ManagedSite(Management) with
        {
            Services = [new PostgresService("db", "example-1", storage, "application", "db-password", "db.sops.yaml#password")]
        };

        // Act
        var result = InventoryValidator.Validate(site);

        // Assert
        result.ValidationErrors().Keys.ShouldContain("hosts[0].management");
    }
}
