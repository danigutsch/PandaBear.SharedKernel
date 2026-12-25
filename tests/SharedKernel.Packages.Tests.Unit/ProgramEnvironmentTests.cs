namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests what the programs of a run inherit from the caller's environment.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[Collection(DecoderEnvironmentGroup.Name)]
public sealed class ProgramEnvironmentTests
{
    [Fact]
    public async Task An_elevated_program_gets_a_fixed_environment()
    {
        // Arrange
        using var path = new EnvironmentVariableScope("PATH", "/planted" + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
        using var scenario = new PackageSetupScenario("""{"apt":["example-tool"]}""");

        // Act
        await scenario.Apply();

        // Assert
        var elevated = scenario.Host.Runs.ShouldHaveSingleItem(static run => run.FileName == "/usr/bin/sudo" && run.ArgumentList.Count > 1);
        elevated.ArgumentList.ShouldBe([
            "--", "/usr/bin/env", "-i", "PATH=/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL=C", "DEBIAN_FRONTEND=noninteractive",
            "/usr/bin/apt-get", "--no-remove", "-y", "install", "--", "example-tool",
        ]);
    }

    [Theory]
    [InlineData("GITHUB_TOKEN")]
    [InlineData("FORGEJO_TOKEN")]
    public async Task No_program_of_the_account_inherits_a_forge_token(string name)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(name, "inherited");
        using var scenario = new PackageSetupScenario(
            """{"cargo":["example=1.2.3"],"npm":["example-cli=1.2.3"]}""",
            """ "installation":{"npm":"mise"},"mise":{"tools":[{"name":"node","version":"24"}]}""");

        // Act
        await scenario.Apply();

        // Assert
        string[] programs = ["mise which node", "mise which npm", "mise use", "mise ls", "npm install", "npm ls", "/fake/cargo install", "/fake/cargo-binstall"];
        programs.ShouldAllSatisfy(program => scenario.Host.Commands.ShouldContain(command => command.Contains(program, StringComparison.Ordinal)));
        scenario.Host.Runs.ShouldAllSatisfy(run => run.Environment.Keys.ShouldNotContain(name, string.Join(' ', run.ArgumentList)));
    }
}
