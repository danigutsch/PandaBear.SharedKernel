using static SharedKernel.Workstation.Tests.Unit.PrivateScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests private files with the access control lists of a real Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "PrivateFiles")]
public sealed class WindowsPrivateFilesTests
{
    [WindowsFact]
    public async Task A_value_is_delivered_and_recorded()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var step = scenario.Step(Raw);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed(Raw.Target).ShouldBe(Secret);
        var isDelivered = await scenario.IsDelivered(Revision, Raw);
        isDelivered.ShouldBeTrue();
    }

    [WindowsFact]
    public async Task A_private_home_file_that_takes_the_rules_of_its_directory_is_replaced()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "same").WithInstalled("target", "same").Step(new HomeFile("source", "target", "private"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe(["correct the permissions of target"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
    }
}
