using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that PowerShell modules reach their minimum version, and that no declared value is part of a script.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PowerShellModuleSetupTests
{
    private const string Section = """ "powershellModules":[{"name":"Example.Module","minimumVersion":"5.7.1","repository":"PSGallery"}]""";
    private const string Pending = "install the PowerShell module Example.Module 5.7.1 or later from PSGallery";

    [Fact]
    public async Task An_absent_module_is_installed_for_the_account_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);
        var plan = await scenario.Plan();
        var previewed = scenario.Host.Writes.Count;

        // Act
        var report = await scenario.Apply();

        // Assert
        previewed.ShouldBe(0);
        plan.ShouldHavePending(Pending);
        var step = plan.Steps.ShouldHaveSingleItem();
        step.Phase.ShouldBe(PackageSetupPhase.Modules);
        step.Privilege.ShouldBe(PackageChangePrivilege.Unprivileged);
        report.ShouldBeComplete();
        scenario.Host.Writes.ShouldHaveSingleItem();
        var second = await scenario.Apply();
        second.ShouldBeComplete();
        second.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task Declared_values_are_arguments_after_a_fixed_script()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);

        // Act
        await scenario.Apply();

        // Assert
        var runs = scenario.Host.Runs.Select(static run => run.ArgumentList.ToArray()).ToArray();
        runs.ShouldAllSatisfy(static arguments =>
        {
            arguments[..4].ShouldBe(["-NoLogo", "-NoProfile", "-NonInteractive", "-CommandWithArgs"]);
            arguments[4].ShouldContain("$args[0]", StringComparison.Ordinal);
            arguments[4].ShouldNotContain("Example", StringComparison.Ordinal);
            arguments[4].ShouldNotContain("5.7.1", StringComparison.Ordinal);
            arguments[4].ShouldNotContain("PSGallery", StringComparison.Ordinal);
            arguments[5].ShouldBe("Example.Module");
        });
        var install = runs.ShouldHaveSingleItem(static arguments => arguments[4].Contains("Install-PSResource", StringComparison.Ordinal));
        install[4].ShouldContain("-Scope CurrentUser -TrustRepository", StringComparison.Ordinal);
        install[5..].ShouldBe(["Example.Module", "[5.7.1,)", "PSGallery"]);
    }

    [Theory]
    [InlineData("5.7.1", 0)]
    [InlineData("3.4.0\n6.0.0", 0)]
    [InlineData("5.7.1.0", 0)]
    [InlineData("5.7", 1)]
    [InlineData("3.4.0\n5.7.0", 1)]
    [InlineData("", 1)]
    public async Task Any_installed_version_from_the_minimum_satisfies_the_declaration(string installed, int pending)
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);
        scenario.Host.Modules["Example.Module"] = installed;

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Problems.ShouldBeEmpty();
        plan.Steps.Count.ShouldBe(pending);
    }

    [Fact]
    public async Task A_short_version_equals_one_with_trailing_zeros()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section.Replace("5.7.1", "5.7.0", StringComparison.Ordinal));
        scenario.Host.Modules["Example.Module"] = "5.7";

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeSettled();
    }

    [Fact]
    public async Task An_unparsable_version_is_a_problem_and_nothing_is_installed()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);
        scenario.Host.Modules["Example.Module"] = "5.7.1\nnewest";

        // Act
        var report = await scenario.Apply();

        // Assert
        var problem = report.Remaining.Problems.ShouldHaveSingleItem();
        problem.Phase.ShouldBe(PackageSetupPhase.Modules);
        problem.Message.ShouldBe("pwsh printed a version of Example.Module that cannot be read.");
        scenario.Host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_program_is_a_problem_of_this_phase_only()
    {
        // Arrange
        using var scenario = new DesktopScenario("""{"cargo":["example=1.2.3"]}""", Section) { NotOnPath = ["pwsh"] };

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldBe("pwsh was not found on PATH; these modules await it: Example.Module.");
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Applied);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_that_is_only_in_the_homebrew_prefix_is_used()
    {
        // Arrange
        using var prefix = new HomebrewPrefix("pwsh");
        using var scenario = new DesktopScenario("{}", $"{Section},{prefix.Section}") { NotOnPath = ["pwsh"] };
        scenario.InstallHomebrew(prefix.Path, prefix.Path);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.ProgramsNamed("pwsh").ShouldBe([prefix.Program("pwsh")]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_program_of_the_homebrew_prefix_wins_over_the_path()
    {
        // Arrange
        using var prefix = new HomebrewPrefix("pwsh");
        using var scenario = new DesktopScenario("{}", $"{Section},{prefix.Section}");
        scenario.InstallHomebrew(prefix.Path, prefix.Path);

        // Act
        await scenario.Apply();

        // Assert
        scenario.ProgramsNamed("pwsh").ShouldBe([prefix.Program("pwsh")]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_in_a_search_path_wins_over_the_homebrew_prefix()
    {
        // Arrange
        using var prefix = new HomebrewPrefix("pwsh");
        using var scenario = new DesktopScenario("{}", $"{Section},{prefix.Section}" + ""","installation":{"searchPaths":[".local/bin"]}""");
        scenario.InstallHomebrew(prefix.Path, prefix.Path);
        var expected = Path.Combine(scenario.Home, ".local", "bin", "pwsh");
        FakeExecutable.WriteScript(expected, "exit 1\n");

        // Act
        await scenario.Apply();

        // Assert
        scenario.ProgramsNamed("pwsh").ShouldBe([expected]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_homebrew_prefix_of_another_account_is_not_searched()
    {
        // Arrange
        using var prefix = new HomebrewPrefix("pwsh");
        using var scenario = new DesktopScenario("{}", $"{Section},{prefix.Section}") { NotOnPath = ["pwsh"] };
        scenario.InstallHomebrew(prefix.Path, prefix.Path);
        scenario.Host.Owners[prefix.Path] = "502";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Remaining.Problems.ShouldHaveSingleItem(static problem => problem.Phase == PackageSetupPhase.Modules)
            .Message.ShouldBe("pwsh was not found on PATH; these modules await it: Example.Module.");
        scenario.ProgramsNamed("pwsh").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Get-Module")]
    [InlineData("Install-PSResource")]
    public async Task A_failed_program_is_reported_and_the_module_stays_pending(string failing)
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);
        scenario.Host.Failing = failing;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Steps.Select(static step => step.Detail).Concat(report.Remaining.Problems.Select(static problem => problem.Message))
            .ShouldHaveSingleItem().ShouldBe("pwsh failed with exit code 1. synthetic failure");
    }

    [Fact]
    public async Task The_program_gets_no_forge_token_and_a_private_cache_that_is_removed()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", Section);

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Runs.ShouldAllSatisfy(run =>
        {
            run.WorkingDirectory.ShouldBe(scenario.Home);
            ProcessEnvironment.ForgeTokenVariableNames.ShouldAllSatisfy(name => run.Environment.ContainsKey(name).ShouldBeFalse());
            var cache = run.Environment["XDG_CACHE_HOME"].ShouldNotBeNull();
            Path.IsPathFullyQualified(cache).ShouldBeTrue();
            Directory.Exists(cache).ShouldBeFalse();
        });
    }
}
