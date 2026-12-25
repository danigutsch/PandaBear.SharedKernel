namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that mise tools are selected for the account without elevation.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class MiseToolSetupTests
{
    [Fact]
    public async Task A_missing_tool_is_selected_unprivileged_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithNode();
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply(allowElevation: false);

        // Assert
        plan.ShouldHavePending("select node@24 with mise");
        plan.Steps[0].Privilege.ShouldBe(PackageChangePrivilege.Unprivileged);
        report.ShouldBeComplete();
        var use = scenario.Host.Runs.ShouldHaveSingleItem(static run => run.ArgumentList.Contains("use"));
        use.FileName.ShouldBe("/fake/mise");
        use.ArgumentList.ShouldBe(["use", "--global", "node@24"]);
        use.WorkingDirectory.ShouldBe(scenario.Home);
        use.Environment["MISE_NODE_VERIFY"].ShouldBe("true");
        scenario.Host.Elevated.ShouldBeEmpty();
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("24", 0)]
    [InlineData("24.1.0", 0)]
    [InlineData("240.1.0", 1)]
    [InlineData("22.1.0", 1)]
    public async Task The_declared_version_matches_by_whole_parts(string active, int pending)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithNode();
        scenario.Host.SetTool("node", active);

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.Count.ShouldBe(pending);
    }

    [Theory]
    [InlineData("""{"node":[{"version":"24.1.0","installed":false,"active":true}]}""")]
    [InlineData("""{"node":[{"version":"24.1.0","installed":true,"active":false}]}""")]
    [InlineData("""{"node":[]}""")]
    public async Task A_tool_that_is_not_installed_and_active_is_pending(string listed)
    {
        // Arrange
        var setup = new MiseToolSetup(
            [new MiseTool("node", "24")], InstallerSamples.Executables(), ScriptedProcessRunner.Returning(new ProcessOutput(0, listed)),
            ScriptedProcessRunner.InOrder(), InstallerSamples.Home);

        // Act
        var observation = await setup.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.Steps.ShouldHaveSingleItem();
        observation.Problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, "not json")]
    [InlineData(0, "[]")]
    [InlineData(0, """{"node":{}}""")]
    [InlineData(1, "")]
    public async Task An_unreadable_tool_list_is_a_problem(int exitCode, string listed)
    {
        // Arrange
        var setup = new MiseToolSetup(
            [new MiseTool("node", "24")], InstallerSamples.Executables(), ScriptedProcessRunner.Returning(new ProcessOutput(exitCode, listed)),
            ScriptedProcessRunner.InOrder(), InstallerSamples.Home);

        // Act
        var observation = await setup.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.Steps.ShouldBeEmpty();
        observation.Problems.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Without_mise_the_tools_await_it()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithNode();
        scenario.NotOnPath = ["mise"];

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        var problem = report.Remaining.Problems.ShouldHaveSingleItem();
        problem.Phase.ShouldBe(PackageSetupPhase.Tools);
        problem.Message.ShouldBe("mise was not found on PATH; these tools await it: node@24.");
    }

    [Fact]
    public async Task A_failed_selection_stays_pending()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithNode();
        scenario.Host.Failing = "mise use";

        // Act
        var report = await scenario.Apply();

        // Assert
        var step = report.Steps.ShouldHaveSingleItem();
        step.Outcome.ShouldBe(PackageChangeOutcome.Failed);
        step.Detail.ShouldNotBeNull().ShouldContain("synthetic failure", StringComparison.Ordinal);
        report.Remaining.Steps.ShouldHaveSingleItem();
    }
}
