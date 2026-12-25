namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests which environment Homebrew inherits.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[Collection(DecoderEnvironmentGroup.Name)]
public sealed class HomebrewEnvironmentTests
{
    [Theory]
    [InlineData("GITHUB_TOKEN")]
    [InlineData("FORGEJO_TOKEN")]
    [InlineData("HOMEBREW_GITHUB_API_TOKEN")]
    public async Task No_run_inherits_a_forge_token(string name)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(name, "inherited");
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", """ "brew":{"disableAnalytics":true}""");
        scenario.Host.Analytics = "InfluxDB analytics are enabled.\n";

        // Act
        await scenario.Apply();

        // Assert
        var runs = scenario.Host.Runs.Where(static run => run.FileName.EndsWith("/bin/brew", StringComparison.Ordinal)).ToArray();
        runs.ShouldNotBeEmpty();
        runs.ShouldAllSatisfy(run => run.Environment.Keys.ShouldNotContain(name));
    }
}
