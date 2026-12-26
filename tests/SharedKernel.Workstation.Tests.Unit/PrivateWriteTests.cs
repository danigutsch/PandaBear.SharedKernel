using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.PrivateScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Tests the writes that check the open file, which Windows needs. Linux runs them with its own permissions, so the order of the checks is
/// tested without a Windows host.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "PrivateFiles")]
[SupportedOSPlatform("linux")]
public sealed class PrivateWriteTests
{
    private static readonly PrivateFile Member = new("settings.json", "json-member", "service.token", "token");

    [LinuxFact]
    public async Task A_new_file_and_its_receipt_are_private_and_leave_no_staged_file()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var step = scenario.CheckingStep(Raw);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed(Raw.Target).ShouldBe(Secret);
        scenario.Home.ModeOf(Raw.Target).ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.ModeOf(Path.GetDirectoryName(Raw.Target)!).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        Directory.GetFileSystemEntries(scenario.Home.PathOf(Path.GetDirectoryName(Raw.Target)!)).ShouldHaveSingleItem();
        var isDelivered = await scenario.IsDelivered(Revision, Raw);
        isDelivered.ShouldBeTrue();
        await StepRun.ShouldBeSatisfied(step);
    }

    [LinuxTheory]
    [InlineData("{}", "update settings.json")]
    [InlineData("{\n  \"token\": \"disposable-value-7f3a\"\n}\n", "correct the permissions of settings.json")]
    public async Task An_installed_file_that_others_can_read_is_replaced(string installed, string expected)
    {
        // Arrange
        using PrivateScenario scenario = new();
        scenario.Home.WithInstalled("settings.json", installed, HomeFileModes.OwnerOnly | UnixFileMode.OtherRead);

        // Act
        var report = await StepRun.Apply(scenario.CheckingStep(Member));

        // Assert
        report.Steps[0].Observed.Descriptions()[0].ShouldBe(expected);
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.ModeOf("settings.json").ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.Installed("settings.json").ShouldContain(Secret, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_file_that_changed_after_it_was_read_is_kept()
    {
        // Arrange
        using PrivateScenario scenario = new();
        scenario.Home.WithInstalled("settings.json", "{}", HomeFileModes.OwnerOnly);

        // Act
        var report = await StepRun.Apply(new InterferingStep(scenario.CheckingStep(Member), () => scenario.Home.WithInstalled("settings.json", """{ "mine": 1 }""")));

        // Assert
        report.Failure().ShouldBe("error: settings.json changed after it was read, and was kept. Run the command again.");
        scenario.Home.Installed("settings.json").ShouldBe("""{ "mine": 1 }""");
        Directory.GetFiles(scenario.Home.Home).ShouldHaveSingleItem();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_is_not_followed(bool isDirectory)
    {
        // Arrange
        using PrivateScenario scenario = new();
        var outside = Directory.CreateDirectory(Path.Join(scenario.Home.Assets, "outside")).FullName;
        if (isDirectory)
        {
            Directory.CreateSymbolicLink(scenario.Home.PathOf(".config"), outside);
        }
        else
        {
            Directory.CreateDirectory(scenario.Home.PathOf(".config/example"), HomeFileModes.OwnerOnlyDirectory);
            File.CreateSymbolicLink(scenario.Home.PathOf(Raw.Target), Path.Join(outside, "file"));
        }

        // Act
        var report = await StepRun.Apply(scenario.CheckingStep(Raw));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        Directory.GetFileSystemEntries(outside).ShouldBeEmpty();
    }
}
