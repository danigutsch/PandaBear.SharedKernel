namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="TailscaleStep"/> keeps Tailscale connected while nobody is signed in.</summary>
[Trait(TestTraitNames.CapabilityName, "Tailscale")]
public sealed class TailscaleStepTests
{
    [Fact]
    public async Task An_apply_turns_the_mode_on_and_changes_nothing_else()
    {
        // Arrange
        var mode = "false";
        List<string> writes = [];
        var step = TailscaleScenario.Step(arguments =>
        {
            if (arguments == "set --unattended")
            {
                writes.Add(arguments);
                mode = "true";
                return new ProcessOutput(0, string.Empty);
            }

            arguments.ShouldBe("get unattended");
            return new ProcessOutput(0, mode + "\n");
        });

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        writes.ShouldHaveSingleItem();
        await StepRun.ShouldBeSatisfied(step);
    }

    [Fact]
    public async Task A_plan_needs_no_elevation_and_only_reads()
    {
        // Arrange
        var step = TailscaleScenario.Step(static arguments => arguments == "get unattended" ? new ProcessOutput(0, "false\n") : throw new InvalidOperationException(arguments));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        var change = observation.PlannedChanges.ShouldHaveSingleItem();
        change.Description.ShouldBe("keep Tailscale connected while nobody is signed in");
        change.Privilege.ShouldBe(ChangePrivilege.Unprivileged);
    }

    [Fact]
    public async Task A_mode_that_tailscale_does_not_keep_is_a_failure()
    {
        // Arrange
        var step = TailscaleScenario.Step(static _ => new ProcessOutput(0, "false\n"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe("error: Tailscale did not keep the unattended mode.");
    }

    [Theory]
    [InlineData(0, "", "Tailscale printed an unattended mode that is not understood.")]
    [InlineData(1, "", "Reading the unattended mode of Tailscale failed with exit code 1.")]
    public async Task A_mode_that_cannot_be_read_blocks_the_step(int exitCode, string printed, string reason)
    {
        // Arrange
        var step = TailscaleScenario.Step(_ => new ProcessOutput(exitCode, printed));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task A_host_without_tailscale_blocks_the_step()
    {
        // Arrange
        TailscaleStep step = new(new TailscaleDeclaration(true), null, new ScriptedProcessRunner(static (_, _, _) => throw new InvalidOperationException("Nothing may run.")));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("Tailscale is not installed.");
    }
}
