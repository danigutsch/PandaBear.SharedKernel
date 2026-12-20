using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the bounded service plan against native-shaped Docker and Forgejo observations.</summary>
public sealed class ServiceObservationTests
{
    [Theory]
    [InlineData("matched", 0)]
    [InlineData("new", 3)]
    [InlineData("moved", 1)]
    [InlineData("cipher", 1)]
    [InlineData("image", 1)]
    [InlineData("mount", 1)]
    [InlineData("port", 1)]
    [InlineData("api", 1)]
    [InlineData("unhealthy", 1)]
    [InlineData("invalid-json", 1)]
    [InlineData("invalid-runtime", 1)]
    [InlineData("invalid-mount", 1)]
    [InlineData("invalid-ports", 1)]
    public async Task Plan_reports_only_the_selected_project_differences(string scenario, int changes)
    {
        // Arrange
        var site = ServiceArtifactFixture.Site();
        var images = new Dictionary<string, string>(StringComparer.Ordinal) { ["forge"] = "forge-image", ["store"] = "store-image" };
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "digest", images, "credentials");
        var observer = ServiceObservationFixture.Runner(() => scenario);

        // Act
        var result = await ServiceObservation.Read(site.Hosts[0], observer, inputs, [.. site.Services], TestContext.Current.CancellationToken);

        // Assert
        var observed = result.ShouldBeSuccess();
        observed.Changes.Count.ShouldBe(changes);
        observed.ExtraMembers.ShouldBe(scenario == "moved");
        if (scenario is "image" or "unhealthy" or "mount" or "port")
        {
            observed.Recreate.ToArray().ShouldBe(["forge"]);
        }

        observer.Runs.ShouldNotContain(static call => call.Arguments.Contains("up") || call.Arguments.Contains("exec"));
    }

    [Theory]
    [InlineData("invalid-state")]
    [InlineData("duplicate")]
    [InlineData("list-failure")]
    public async Task Undecidable_guest_ownership_withholds_a_plan(string scenario)
    {
        // Arrange
        var site = ServiceArtifactFixture.Site();
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), [], "digest", new Dictionary<string, string>(StringComparer.Ordinal), "credentials");
        var observer = ServiceObservationFixture.Runner(() => scenario);

        // Act
        var result = await ServiceObservation.Read(site.Hosts[0], observer, inputs, [.. site.Services], TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        observer.Runs.ShouldNotContain(static call => call.Arguments.Contains("up"));
    }
}
