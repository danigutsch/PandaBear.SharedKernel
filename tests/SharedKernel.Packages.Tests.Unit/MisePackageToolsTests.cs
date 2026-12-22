using static SharedKernel.Packages.Tests.Unit.InstallerSamples;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that npm is selected and run through mise without installing tools.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class MisePackageToolsTests
{
    [Fact]
    public async Task Npm_runs_through_mise_offline_and_other_programs_are_unchanged()
    {
        // Arrange
        var runner = ScriptedProcessRunner.Answering(static run => run.StartInfo.ArgumentList[0] == "which"
            ? new ProcessOutput(0, $"/selected/bin/{run.StartInfo.ArgumentList[1]}\n")
            : new ProcessOutput(0, "{}"));
        var tools = await MisePackageTools.Select(Executables(), runner, Home, TestContext.Current.CancellationToken);
        var reader = new NpmPackageReader(tools.Wrap(runner), tools.Find("npm").ShouldNotBeNull());

        // Act
        var installed = await reader.ListInstalled(TestContext.Current.CancellationToken);

        // Assert
        installed.IsSuccess.ShouldBeTrue();
        tools.Find("cargo").ShouldBe("/fake/cargo");
        var start = runner.Runs[^1].StartInfo;
        start.FileName.ShouldBe("/fake/mise");
        string.Join(' ', start.ArgumentList).ShouldBe("exec --no-deps -- /selected/bin/npm ls --global --depth=0 --json");
        start.Environment["MISE_AUTO_INSTALL"].ShouldBe("false");
        start.Environment["MISE_EXEC_AUTO_INSTALL"].ShouldBe("false");
        start.Environment["MISE_OFFLINE"].ShouldBe("true");
        start.WorkingDirectory.ShouldBe(Home);
    }

    [Theory]
    [InlineData("node")]
    [InlineData("npm")]
    public async Task Npm_is_missing_when_mise_selects_no_node_or_no_npm(string unavailable)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Answering(run => run.StartInfo.ArgumentList[1] == unavailable
            ? new ProcessOutput(1, "")
            : new ProcessOutput(0, $"/selected/bin/{run.StartInfo.ArgumentList[1]}\n"));

        // Act
        var tools = await MisePackageTools.Select(Executables(), runner, Home, TestContext.Current.CancellationToken);

        // Assert
        tools.Find("npm").ShouldBeNull();
    }

    [Fact]
    public async Task Npm_is_missing_without_mise_and_nothing_is_run()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder();

        // Act
        var tools = await MisePackageTools.Select(
            new ExecutableMap(static command => command == "mise" ? null : "/fake/" + command), runner, Home, TestContext.Current.CancellationToken);

        // Assert
        tools.Find("npm").ShouldBeNull();
        runner.Runs.ShouldBeEmpty();
    }
}
