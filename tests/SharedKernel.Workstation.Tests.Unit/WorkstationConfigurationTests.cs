namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="WorkstationConfiguration"/> accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationConfiguration")]
public sealed class WorkstationConfigurationTests
{
    [Fact]
    public async Task Every_section_is_read()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""
            {
              "version": 1,
              "userUnits": { "units": ["example.timer"], "reloadUnits": ["example.service"] },
              "acPower": { "standbySeconds": 0, "hibernateSeconds": 3600, "markerKey": "SOFTWARE\\Example\\PendingPowerActivation" },
              "hyperVFirewall": {
                "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444",
                "remoteAddresses": ["198.51.100.0/24"],
                "rules": [{ "name": "example-web", "displayName": "Example web", "acceptedDisplayNames": ["Old"], "protocol": "TCP", "port": "8443" }],
                "localAddressCommand": ["C:\\Example\\overlay.exe", "addresses"]
              },
              "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow", "aliases": ["ExampleWeb"] }] },
              "libvirtNetworks": { "connection": "qemu:///system", "stopped": ["example-net"] },
              "podmanPrune": { "olderThanHours": 48, "resources": ["container"] },
              "gitHubCliBridge": { "host": "github.com", "credentialCli": "/opt/example/gh", "cli": "/usr/bin/gh", "shim": "~/bin/gh" }
            }
            """);

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.UserUnits!.ReloadUnits.ShouldBe(["example.service"]);
        configuration.AcPower!.HibernateSeconds.ShouldBe(3600u);
        configuration.HyperVFirewall!.Rules.ShouldHaveSingleItem().AcceptedDisplayNames.ShouldBe(["Old"]);
        configuration.Ufw!.Rules.ShouldHaveSingleItem().Aliases.ShouldBe(["ExampleWeb"]);
        configuration.LibvirtNetworks!.Stopped.ShouldBe(["example-net"]);
        configuration.PodmanPrune!.OlderThanHours.ShouldBe(48);
        configuration.GitHubCliBridge!.Shim.ShouldBe("~/bin/gh");
    }

    [Fact]
    public async Task A_section_that_the_file_leaves_out_is_null()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.UserUnits.ShouldBeNull();
        configuration.GitHubCliBridge.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{ "version": 2 }""", "$.version must be 1.")]
    [InlineData("""{ "version": 1, "userUnits": { "units": ["a.timer", "a.timer"] } }""", "$.userUnits.units lists a.timer more than once.")]
    [InlineData("""{ "version": 1, "userUnits": { "units": [null] } }""", "$.userUnits.units[0]")]
    [InlineData("""{ "version": 1, "ufw": { "rules": [null] } }""", "$.ufw.rules[0]")]
    [InlineData("""{ "version": 1, "ufw": { "rules": [{ "port": "x", "action": "allow" }] } }""", "$.ufw.rules[0].port must be")]
    [InlineData("""{ "version": 1, "acPower": { "standbySeconds": 0, "hibernateSeconds": 0 } }""", "is not valid at $.acPower")]
    [InlineData("""{ "version": 1, "unknown": {} }""", "unknown")]
    [InlineData("""{ "version": 1, "podmanPrune": { "olderThanHours": 1, "resources": [], "all": true } }""", "all")]
    public async Task A_file_that_is_not_valid_names_the_file_and_the_problem(string content, string problem)
    {
        // Arrange
        using var root = ConfiguredRoot.Create(content);
        Func<Task> read = async () => await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(".config/sharedkernel-workstation.json", StringComparison.Ordinal);
        exception.Message.ShouldContain(problem, StringComparison.Ordinal);
    }
}
