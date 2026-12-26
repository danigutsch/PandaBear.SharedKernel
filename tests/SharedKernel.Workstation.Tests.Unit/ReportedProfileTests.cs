using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.ReportedProfileScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which file that PowerShell names as the profile gets the line.</summary>
[Trait(TestTraitNames.CapabilityName, "PowerShellProfile")]
[UnsupportedOSPlatform("windows")]
public sealed class ReportedProfileTests
{
    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_profile_outside_the_home_directory_gets_the_line_and_is_named_in_a_note()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var step = profiles.WithRedirected("$mine = 1\n").Step(profiles.Redirected);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var content = await File.ReadAllTextAsync(profiles.Redirected, TestContext.Current.CancellationToken);
        content.ShouldBe($"$mine = 1\n{profiles.Line}\n");
        profiles.Notes[0].ShouldBe($"{profiles.Redirected} gets one line that runs {profiles.Home.PathOf(Script)}.");
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_line_with_another_case_names_another_file_on_linux()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var other = PowerShellProfile.Source(profiles.Home.PathOf(".config/Example/profile.ps1"));
        var step = profiles.WithRedirected(other + "\n").Step(profiles.Redirected);

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        var content = await File.ReadAllTextAsync(profiles.Redirected, TestContext.Current.CancellationToken);
        content.ShouldBe($"{other}\n{profiles.Line}\n");
    }

    [Fact(SkipType = typeof(ReportedProfileScenario), SkipUnless = nameof(IsAvailable), Skip = UnavailableReason)]
    public async Task A_line_that_reaches_the_script_on_another_way_counts()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        _ = profiles.Home.WithInstalled(Script, Content);
        var link = Path.Join(profiles.Outside, "link");
        Directory.CreateSymbolicLink(link, profiles.Home.PathOf(".config/example"));
        var line = PowerShellProfile.Source(Path.Join(link, "profile.ps1"));

        // Act
        var observation = await StepRun.Plan(profiles.WithRedirected(line).Step(profiles.Redirected));

        // Assert
        observation.Descriptions().ShouldNotContain(static change => change.Contains(Name, StringComparison.Ordinal));
        observation.Reason.ShouldBeNull();
    }

    [UnixFact]
    public async Task A_script_that_is_the_profile_itself_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        var program = home.Program("pwsh", $"printf '%s' '{home.PathOf(Profile)}'");
        PowerShellProfile profile = new(new PowerShellProgram(home.Home) { Executable = program }, static _ => { });
        HomeDescent script = new(home.Home, RepositoryPath.Parse(Profile), AllowsGroupWrite: true);
        Func<Task> plan = async () => await profile.Plan(script, default, TestContext.Current.CancellationToken);

        // Act
        var exception = await plan.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The target is the profile itself. Choose another file, which the profile then runs.");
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

    [LinuxFact]
    public async Task A_profile_that_is_a_link_is_refused_and_its_target_is_kept()
    {
        // Arrange
        using ReportedProfileScenario profiles = new();
        var real = Path.Join(profiles.Outside, "real.ps1");
        await File.WriteAllTextAsync(real, "$mine = 1\n", TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(profiles.Redirected)!);
        File.CreateSymbolicLink(profiles.Redirected, real);

        // Act
        var report = await StepRun.Apply(profiles.Step(profiles.Redirected));

        // Assert
        report.IsBlocked.ShouldBeTrue();
        var kept = await File.ReadAllTextAsync(real, TestContext.Current.CancellationToken);
        kept.ShouldBe("$mine = 1\n");
    }

    [UnixTheory]
    [InlineData(false, true, "PowerShell 7 is not installed, so the profile was not checked for a line that runs " + Script + ".")]
    [InlineData(true, false, "PowerShell names the profile of another home directory, so no profile was checked for a line that runs " + Script + ".")]
    public async Task Without_an_answer_of_the_shell_only_the_script_is_installed(bool isInstalled, bool isAsked, string note)
    {
        // Arrange
        using ReportedProfileScenario profiles = new();

        // Act
        var report = await StepRun.Apply(profiles.Step(string.Empty, isInstalled, isAsked));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        profiles.Home.Installed(Script).ShouldBe(Content);
        profiles.Notes[0].ShouldBe(note);
    }
}
