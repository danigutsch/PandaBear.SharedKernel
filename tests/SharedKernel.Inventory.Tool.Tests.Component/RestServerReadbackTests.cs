using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Requires the private restic server's native HTTP refusal at the site's selected listener.</summary>
public sealed class RestServerReadbackTests
{
    [Fact]
    public async Task A_responsive_HTTP_endpoint_cannot_hide_a_different_native_account_file()
    {
        // Arrange
        var host = new InventoryHost("backup", [], [new InventoryAddress("lan", "192.0.2.55")], new Dictionary<string, string>(StringComparer.Ordinal));
        var service = new RestServerService("archive", "backup", "/srv/backup", [new("laptop", new ServicePassword("hash", "user.sops.yaml#value"))])
        {
            Http = new ServiceHttpEndpoint("lan", 8470)
        };
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(run.FileName == "/usr/bin/docker" ? 1 : 0, "401"));

        // Act
        var result = await RestServerReadback.Check(observer, host, service, "aabb00112233", TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeFalse();
        observer.Runs.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(true, 0, "401", true)]
    [InlineData(true, 0, "200", false)]
    [InlineData(true, 1, "401", false)]
    [InlineData(false, 0, "", true)]
    [InlineData(false, 1, "", false)]
    public async Task Reads_exposed_ipv6_and_container_only_HTTP_authentication(bool exposed, int exit, string status, bool healthy)
    {
        // Arrange
        var site = new InventoryHost("backup", [], [new InventoryAddress("lan", "2001:db8::40")], new Dictionary<string, string>(StringComparer.Ordinal));
        var service = new RestServerService("archive", "backup", "/srv/backup", [new("laptop", new ServicePassword("hash", "user.sops.yaml#value"))]) { Http = exposed ? new ServiceHttpEndpoint("lan", 8470) : null };
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(exit, status));

        // Act
        var observed = await RestServerReadback.Check(observer, site, service, "aabb00112233", TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBe(healthy);
        observer.Runs[0].Arguments.ShouldContain("laptop");
        var native = observer.Runs[1];
        native.FileName.ShouldBe(exposed ? "/usr/bin/curl" : "/usr/bin/docker");
        native.Arguments.ShouldContain(exposed ? "http://[2001:db8::40]:8470/" : "aabb00112233");
    }
}
