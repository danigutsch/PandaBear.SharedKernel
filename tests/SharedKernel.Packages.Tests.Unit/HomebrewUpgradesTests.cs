namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that available Homebrew upgrades are information: they change neither the host nor the result.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class HomebrewUpgradesTests
{
    private const string Outdated = "outdated --quiet";
    private const string Packages = """{"brew":["example-tool"]}""";

    [Fact]
    public async Task Upgrades_are_listed_by_name_and_nothing_is_upgraded()
    {
        // Arrange
        using var scenario = new DesktopScenario(Packages, """ "brew":{"reportOutdated":true}""");
        scenario.Host.Upgrades.AddRange(["wget", "example-tool"]);
        var plan = await scenario.Plan();

        // Act
        var report = await scenario.Apply();

        // Assert
        plan.HomebrewUpgrades.ShouldBe(["example-tool", "wget"]);
        plan.PendingCount.ShouldBe(1);
        report.ShouldBeComplete();
        report.Remaining.HomebrewUpgrades.ShouldBe(["example-tool", "wget"]);
        report.Remaining.HomebrewUpgradesNotice.ShouldBeNull();
        scenario.Host.Writes.ShouldBe(["/opt/homebrew/bin/brew install --formula example-tool"]);
        scenario.Host.Runs.Where(static run => run.ArgumentList.Contains("outdated")).ShouldAllSatisfy(static run =>
            run.Environment["HOMEBREW_NO_AUTO_UPDATE"].ShouldBe("1", "brew outdated can update Homebrew otherwise."));
        scenario.Host.Commands.Count(static command => command.EndsWith(Outdated, StringComparison.Ordinal)).ShouldBe(2, "One for the plan, and one for the plan after the apply.");
    }

    [Fact]
    public async Task A_report_that_fails_is_a_notice_and_the_host_stays_settled()
    {
        // Arrange
        using var scenario = new DesktopScenario("{}", """ "brew":{"reportOutdated":true}""");
        scenario.Host.Failing = Outdated;

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeSettled();
        plan.HomebrewUpgrades.ShouldBeEmpty();
        plan.HomebrewUpgradesNotice.ShouldBe("the available upgrades could not be read: brew failed with exit code 1. synthetic failure");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"reportOutdated":false}""")]
    public async Task Without_the_setting_the_upgrades_are_not_read(string section)
    {
        // Arrange
        using var scenario = new DesktopScenario(Packages, $"\"brew\":{section}");

        // Act
        await scenario.Apply();

        // Assert
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("outdated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_upgrades_of_a_service_account_are_read_only_after_an_apply()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(""" "brew":{"serviceOwner":"example-service","reportOutdated":true}""", Packages);
        scenario.Host.Upgrades.Add("wget");
        var plan = await scenario.Plan();
        var readByPlan = scenario.Host.Commands.Any(static command => command.EndsWith(Outdated, StringComparison.Ordinal));

        // Act
        var report = await scenario.Apply();

        // Assert
        readByPlan.ShouldBeFalse();
        plan.HomebrewUpgradesNotice.ShouldBe("the available upgrades are listed only after an apply, because brew outdated can update Homebrew when it runs as example-service.");
        report.ShouldBeComplete();
        report.Remaining.HomebrewUpgrades.ShouldBe(["wget"]);
        scenario.Host.Commands.ShouldContain("/usr/bin/sudo -k -n -H -u example-service -- /opt/homebrew/bin/brew " + Outdated);
    }

    [Fact]
    public async Task A_convergence_run_has_no_place_for_the_upgrades_and_does_not_read_them()
    {
        // Arrange
        using var scenario = DesktopScenario.ServiceOwned(""" "brew":{"serviceOwner":"example-service","reportOutdated":true}""", Packages);
        PackagesStep step = new(await scenario.Setup(), allowElevation: false);

        // Act
        var report = await StepRuns.Apply(allowElevation: false, StepRuns.Idle("externals", static () => { }), step);

        // Assert
        report.IsComplete.ShouldBeTrue();
        scenario.Host.Formulae.ShouldContain("example-tool");
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("outdated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_convergence_plan_does_not_read_the_upgrades()
    {
        // Arrange
        using var scenario = new DesktopScenario(Packages, """ "brew":{"reportOutdated":true}""");
        PackagesStep step = new(await scenario.Setup(), allowElevation: false);

        // Act
        var observation = await step.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.PlannedChanges.ShouldHaveSingleItem();
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains("outdated", StringComparison.Ordinal));
    }
}
