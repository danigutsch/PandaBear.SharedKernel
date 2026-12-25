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

    [Theory]
    [InlineData("HOMEBREW_NO_SUDO")]
    [InlineData("HOMEBREW_BOTTLE_DOMAIN")]
    [InlineData("HOMEBREW_API_DOMAIN")]
    [InlineData("HOMEBREW_CURLRC")]
    [InlineData("HOMEBREW_CURL_PATH")]
    [InlineData("HOMEBREW_GIT")]
    public async Task No_run_inherits_a_homebrew_setting(string name)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(name, "inherited");
        using var scenario = new DesktopScenario("""{"brew":["example-tool"]}""", """ "brew":{"allowSudo":true}""");

        // Act
        await scenario.Apply();

        // Assert
        var runs = scenario.Host.Runs.Where(static run => run.FileName.EndsWith("/bin/brew", StringComparison.Ordinal)).ToArray();
        runs.ShouldNotBeEmpty();
        runs.ShouldAllSatisfy(static run => run.Environment.Keys.Where(static key => key.StartsWith("HOMEBREW_", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToArray().ShouldBe([
            "HOMEBREW_NO_AUTO_UPDATE", "HOMEBREW_NO_INSTALLED_DEPENDENTS_CHECK", "HOMEBREW_NO_INSTALL_CLEANUP", "HOMEBREW_NO_INSTALL_UPGRADE"]));
    }
}
