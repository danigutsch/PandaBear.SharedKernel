using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Qualifies guest commissioning across records that predate the second input, pending attempts and independently verified inputs.</summary>
public sealed class ServiceAcceptanceTests
{
    [Theory]
    [InlineData("digest\ncredentials", true)]
    [InlineData("digest\ncredentials\n-\n-", true)]
    [InlineData("digest\ncredentials\n-\ndigest:previous", true)]
    [InlineData("digest\ncredentials\nretry\ndigest:credentials", true)]
    [InlineData("digest\ncredentials\n-\ndigest:credentials", false)]
    public async Task Journal_commissioning_requires_a_completed_readback_for_the_selected_inputs(string markers, bool needsReadback)
    {
        // Arrange
        var host = ServiceArtifactFixture.Site().Hosts[0];
        var logs = new VictoriaLogsService("journal", host.Id, "/srv/test/journal", 14, 1_000_000_000, "reader",
            new("log-password", "site.sops.yaml#password"));
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "digest",
            new Dictionary<string, string>(StringComparer.Ordinal) { [logs.Id] = "journal-image" }, "credentials");
        var observer = ScriptedProcessRunner.Answering(run => new(0, run.Arguments.Contains("observe") ? markers : ""));

        var result = await ServiceObservation.Read(host, observer, inputs, [logs], TestContext.Current.CancellationToken);

        // Act
        var differences = result.ShouldBeSuccess().Changes;

        // Assert
        differences.Contains("finish independent service readback", StringComparer.Ordinal).ShouldBe(needsReadback);
        differences.ShouldContain("start service journal");
    }
}
