using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks live Docker network membership separately from the contents of the approved Compose file.</summary>
public sealed class ServiceNetworkTests
{
    [Theory]
    [InlineData(0, "bridge|local", null)]
    [InlineData(0, "overlay|swarm", "ingress-demo")]
    [InlineData(0, "", "ingress-demo")]
    [InlineData(1, "", "ingress-demo")]
    public async Task Requires_a_preexisting_local_bridge_before_applying(int code, string observed, string? missing)
    {
        // Arrange
        var service = new VictoriaMetricsService("metrics", "site", "/srv/metrics", 7) { ExternalNetworks = ["ingress-demo"] };
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            run.Arguments.ShouldBe(["network", "inspect", "--format", "{{.Driver}}|{{.Scope}}", "ingress-demo"]);
            return new ProcessOutput(code, observed);
        });

        // Act
        var result = await ServiceNetworkObservation.Unavailable([service], observer, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(missing);
    }

    [Theory]
    [InlineData("""{"site_aspire":{},"ingress-demo":{}}""", true)]
    [InlineData("""{"site_aspire":{}}""", false)]
    [InlineData("""{"site_aspire":{},"ingress-demo":{},"other":{}}""", false)]
    [InlineData("""{"other_aspire":{},"ingress-demo":{}}""", false)]
    public async Task Requires_exact_membership_in_the_project_and_declared_external_bridges(string networks, bool expected)
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var service = new VictoriaMetricsService("metrics", host.Id, "/srv/metrics", 7) { ExternalNetworks = ["ingress-demo"] };
        const string layout = """[{"Type":"bind","Source":"/srv/metrics","Destination":"/victoria-metrics-data","RW":true}]""" + "\nnull";
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.Arguments[2].Contains(".NetworkSettings.Networks", StringComparison.Ordinal)
            ? layout + "\n" + networks : layout));

        // Act
        var matches = await ServiceRuntime.Matches(observer, host, DeployedService.From(service), service.Id, "0123456789ab", TestContext.Current.CancellationToken);

        // Assert
        matches.ShouldBe(expected);
    }
}
