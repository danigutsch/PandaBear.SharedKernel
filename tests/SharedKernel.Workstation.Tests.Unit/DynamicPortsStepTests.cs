namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="DynamicPortsStep"/> sets the dynamic TCP port range of Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "DynamicPorts")]
public sealed class DynamicPortsStepTests
{
    [Fact]
    public async Task A_plan_names_the_present_range_of_both_families_and_writes_nothing()
    {
        // Arrange
        DynamicPortsScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(
        [
            "set the dynamic TCP ports of ipv4 to 49152 + 16384 instead of 1024 + 13977",
            "set the dynamic TCP ports of ipv6 to 49152 + 16384 instead of 1024 + 13977",
        ]);
        observation.PlannedChanges.ShouldAllSatisfy(static change => change.Privilege.ShouldBe(ChangePrivilege.Elevated));
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_sets_both_families_once()
    {
        // Arrange
        DynamicPortsScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Writes.ShouldBe(["ipv4", "ipv6"]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Fact]
    public async Task A_family_with_the_declared_range_is_left_alone()
    {
        // Arrange
        DynamicPortsScenario host = new();
        host.Ranges["ipv4"] = (49152, 16384);
        host.Stored["ipv4"] = (49152, 16384);

        // Act
        _ = await StepRun.Apply(host.Step());

        // Assert
        host.Writes.ShouldBe(["ipv6"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_range_that_only_lasts_until_the_next_start_is_stored(bool hasOtherStored)
    {
        // Arrange
        DynamicPortsScenario host = new();
        host.Ranges["ipv4"] = host.Ranges["ipv6"] = host.Stored["ipv6"] = (49152, 16384);
        if (hasOtherStored)
        {
            host.Stored["ipv4"] = (1024, 13977);
        }

        // Act
        var observation = await StepRun.Plan(host.Step());
        _ = await StepRun.Apply(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["store the dynamic TCP ports of ipv4, 49152 + 16384, for the next start"]);
        host.Writes.ShouldBe(["ipv4"]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [Fact]
    public async Task A_refused_write_is_reported_with_the_text_of_windows()
    {
        // Arrange
        DynamicPortsScenario host = new() { RefusesWrites = true };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldNotBeNull().ShouldEndWith("failed with exit code 1. Zugriff verweigert.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_write_that_windows_does_not_keep_is_a_failure()
    {
        // Arrange
        DynamicPortsScenario host = new() { LosesWrites = true };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: Windows did not keep the dynamic TCP ports of ipv4.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Startport : 1024\r\n")]
    [InlineData("Startport : 1024\r\nPorts : 13977\r\nMehr : 1\r\n")]
    [InlineData("Startport : 1024\r\nPorts : viele\r\n")]
    public async Task An_output_that_is_not_understood_blocks_the_step(string printed)
    {
        // Arrange
        DynamicPortsScenario host = new() { Printed = printed };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("netsh printed a dynamic port range that is not understood.");
    }

    [WindowsFact]
    public async Task The_ranges_of_a_real_windows_are_understood()
    {
        // Arrange
        DynamicPortsStep step = new(new DynamicPortsDeclaration(49152, 16384), new BoundedProcessRunner(TimeSpan.FromSeconds(30)));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBeNull();
    }
}
