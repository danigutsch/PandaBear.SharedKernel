namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that declared snap plugs are connected and verified by reading them again.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class SnapConnectionSetupTests
{
    [Fact]
    public async Task A_disconnected_plug_is_connected_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection("");
        scenario.Host.SetProgram("snap");
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.ShouldHavePending("connect tool:hardware-observe");
        plan.Steps[0].Phase.ShouldBe(PackageSetupPhase.Connections);
        report.ShouldBeComplete();
        scenario.Host.Elevated.ShouldBe(["sudo /usr/bin/snap connect tool:hardware-observe"]);
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("example tool:hardware-observe :hardware-observe manual", "", 0)]
    [InlineData("example tool:hardware-observe - -", "", 1)]
    [InlineData("example other:hardware-observe :hardware-observe -", "", 1)]
    [InlineData("example tool:hardware-observe :hardware-observe -", ",\"slot\":\"other:observe\"", 1)]
    [InlineData("example tool:hardware-observe other:observe -", ",\"slot\":\"other:observe\"", 0)]
    public async Task Only_the_declared_plug_and_slot_count_as_connected(string row, string slot, int pending)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection(slot);
        scenario.Host.SetProgram("snap");
        scenario.Host.Connections.Add(row);

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.Count.ShouldBe(pending);
        plan.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task A_declared_slot_is_passed_as_its_own_argument()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection(",\"slot\":\"other:observe\"");
        scenario.Host.SetProgram("snap");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.Elevated.ShouldBe(["sudo /usr/bin/snap connect tool:hardware-observe other:observe"]);
    }

    [Theory]
    [InlineData(false, PackageChangeOutcome.ElevationDenied)]
    [InlineData(true, PackageChangeOutcome.Failed)]
    public async Task A_refused_or_failed_connection_stays_pending(bool allowElevation, PackageChangeOutcome expected)
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection("");
        scenario.Host.SetProgram("snap");
        scenario.Host.Failing = "snap connect ";

        // Act
        var report = await scenario.Apply(allowElevation);

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcome.ShouldBe(expected);
        report.Remaining.Steps.ShouldHaveSingleItem();
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_snap_the_connection_is_pending_and_nothing_runs_elevated()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection("");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.ShouldHaveSingleItem().Detail.ShouldBe("/usr/bin/snap is not installed.");
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unreadable_table_is_a_problem()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithConnection("");
        scenario.Host.SetProgram("snap");
        scenario.Host.Failing = "snap connections";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.ShouldBeEmpty();
        plan.Problems.ShouldHaveSingleItem().Phase.ShouldBe(PackageSetupPhase.Connections);
    }

    [Fact]
    public async Task A_table_with_another_header_is_a_problem()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(new ProcessOutput(0, "81ed\n"), new ProcessOutput(0, "Plug Slot\n"));
        var setup = new SnapConnectionSetup([new SnapConnection("tool", "network")], runner, ScriptedProcessRunner.InOrder());

        // Act
        var observation = await setup.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.Steps.ShouldBeEmpty();
        observation.Problems.ShouldHaveSingleItem().ShouldContain("format", StringComparison.Ordinal);
    }
}
