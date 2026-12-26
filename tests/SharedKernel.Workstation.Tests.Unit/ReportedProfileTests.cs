using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ReportedProfileScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what happens when PowerShell reads another file than the managed one as the profile.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
[UnsupportedOSPlatform("windows")]
public sealed class ReportedProfileTests
{
    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_missing_profile_elsewhere_only_runs_the_managed_one()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var step = profiles.Step(profiles.Redirected);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var content = await File.ReadAllTextAsync(profiles.Redirected, TestContext.Current.CancellationToken);
        content.ShouldBe($". '{profiles.Home.PathOf(Target)}'\r\n");
        profiles.Home.Installed(Target).ShouldContain("$managed = 1", StringComparison.Ordinal);
        await StepRun.ShouldBeSatisfied(step);
        profiles.Notes.ShouldBeEmpty();
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_profile_elsewhere_keeps_its_text_and_is_named_in_a_note()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var step = profiles.WithRedirected("$mine = 1\nexit\n$never = 1").Step(profiles.Redirected);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var content = await File.ReadAllTextAsync(profiles.Redirected, TestContext.Current.CancellationToken);
        content.ShouldBe($"$mine = 1\n. '{profiles.Home.PathOf(Target)}'\nexit\n$never = 1");
        profiles.Notes[0].ShouldStartWith($"{profiles.Redirected} keeps its content", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_managed_profile_that_runs_the_other_one_is_refused()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        profiles.Home.WithInstalled(Target, PowerShellProfile.Source(profiles.Redirected));

        // Act
        var observation = await StepRun.Plan(profiles.Step(profiles.Redirected));

        // Assert
        observation.Reason!.ShouldEndWith("which would run it again. Remove that line first.", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_reported_path_that_differs_only_in_case_is_another_file()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        const string reported = "documents/PowerShell/" + Name;

        // Act
        var report = await StepRun.Apply(profiles.Step(profiles.Home.PathOf(reported)));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        profiles.Home.Installed(reported).ShouldBe($". '{profiles.Home.PathOf(Target)}'\r\n");
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_reported_path_that_names_the_managed_file_again_changes_one_file()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        profiles.Home.WithInstalled(Target, "$mine = 1\n");
        Directory.CreateSymbolicLink(profiles.Home.PathOf("documents"), profiles.Home.PathOf("Documents"));

        // Act
        var observation = await StepRun.Plan(profiles.Step(profiles.Home.PathOf($"documents/PowerShell/{Name}")));

        // Assert
        observation.Reason.ShouldBeNull();
        observation.Descriptions().ShouldBe([$"update {Target}"]);
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_line_that_runs_a_path_of_another_case_does_not_run_the_managed_profile()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var other = PowerShellProfile.Source(profiles.Home.PathOf("documents/PowerShell/" + Name));
        var step = profiles.WithRedirected(other + "\n").Step(profiles.Redirected);

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        var content = await File.ReadAllTextAsync(profiles.Redirected, TestContext.Current.CancellationToken);
        content.ShouldBe($"{other}\n. '{profiles.Home.PathOf(Target)}'\n");
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData("PowerShell/" + Name)]
    [InlineData("/example/PowerShell/other.ps1")]
    [InlineData("/example/" + Name)]
    [InlineData("/example/../PowerShell/" + Name)]
    [InlineData("/example\\n/PowerShell/" + Name)]
    [InlineData("/example\\\\two/PowerShell/" + Name)]
    public async Task A_path_that_is_no_profile_is_not_used(string reported)
    {
        // Arrange
        using ReportedProfileScenario profiles = new();

        // Act
        var observation = await StepRun.Plan(profiles.Step(reported));

        // Assert
        observation.Reason!.ShouldStartWith("PowerShell named a file as the profile of the user that is not", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_link_on_the_way_to_the_profile_is_not_followed()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var link = Path.Join(profiles.Outside, "link");
        Directory.CreateDirectory(Path.Join(profiles.Outside, "real"));
        File.CreateSymbolicLink(link, Path.Join(profiles.Outside, "real"));

        // Act
        var observation = await StepRun.Plan(profiles.Step(Path.Join(link, "PowerShell", Name)));

        // Assert
        observation.Reason.ShouldBe($"{link} on the way to the profile is a symbolic link, which is not followed.");
    }

    [UnixFact]
    public async Task Without_a_shell_a_note_says_that_nothing_was_checked()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();

        // Act
        var observation = await StepRun.Plan(profiles.Step(string.Empty, isInstalled: false));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        profiles.Notes.ShouldHaveSingleItem().ShouldBe($"PowerShell 7 is not installed, so {Target} was not checked.");
    }
}
