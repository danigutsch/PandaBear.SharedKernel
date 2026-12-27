using System.Runtime.Versioning;
using SharedKernel.Convergence;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the package setup as a step of a convergence run.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackagesStepTests
{
    private const string Prerequisites = """ "prerequisites":{"apt":["flatpak","snapd"]}""";

    [Fact]
    public async Task A_plan_lists_every_change_in_the_order_of_the_phases_and_changes_nothing()
    {
        // Arrange
        using PackageSetupScenario scenario = new("""{"apt":["example-tool"],"cargo":["example=1.2.3"]}""", Prerequisites);
        var step = await scenario.Step();

        // Act
        var observation = await step.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.PlannedChanges.Select(static change => (change.Description, change.Privilege)).ShouldBe([
            ("install the apt package flatpak", ChangePrivilege.Elevated),
            ("install the apt package snapd", ChangePrivilege.Elevated),
            ("install the apt package example-tool", ChangePrivilege.Elevated),
            ("install the cargo package example=1.2.3", ChangePrivilege.Unprivileged)]);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_runs_the_setup_once_and_ends_satisfied()
    {
        // Arrange
        using PackageSetupScenario scenario = new("""{"apt":["example-tool"]}""", Prerequisites);

        // Act
        var report = await StepRuns.Apply(allowElevation: true, StepRuns.Idle("externals", static () => { }), await scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue();
        report.Steps[1].Outcomes().ShouldBe([
            "install the apt package flatpak: Applied", "install the apt package snapd: Applied", "install the apt package example-tool: Applied"]);
        scenario.Host.Elevated.Count(static command => command.Contains("example-tool", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_change_has_its_reason_and_does_not_stop_the_others()
    {
        // Arrange
        using PackageSetupScenario scenario = new("{}", Prerequisites);
        scenario.Host.Unavailable.Add("flatpak");

        // Act
        var report = await StepRuns.Apply(allowElevation: true, StepRuns.Idle("externals", static () => { }), await scenario.Step());

        // Assert
        report.Steps[1].Executions.Select(static change => change.Outcome).ShouldBe([ChangeOutcome.Failed, ChangeOutcome.Applied]);
        report.Steps[1].Remaining.ShouldNotBeNull().Descriptions().ShouldBe(["install the apt package flatpak"]);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_elevation_only_the_changes_of_the_account_are_applied()
    {
        // Arrange
        using PackageSetupScenario scenario = new("""{"cargo":["example=1.2.3"]}""", """ "prerequisites":{"apt":["snapd"]}""");

        // Act
        var report = await StepRuns.Apply(
            allowElevation: false, StepRuns.Idle("externals", static () => { }), await scenario.Step(allowElevation: false));

        // Assert
        report.Steps[1].Executions.Select(static change => change.Outcome).ShouldBe([ChangeOutcome.ElevationDenied, ChangeOutcome.Applied]);
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [Fact]
    public async Task What_cannot_be_read_blocks_the_step_only_when_nothing_is_pending()
    {
        // Arrange
        using PackageSetupScenario unread = new("""{"cargo":["example=1.2.3"]}""") { NotOnPath = ["cargo"] };
        using PackageSetupScenario pending = new("""{"cargo":["example=1.2.3"]}""", Prerequisites) { NotOnPath = ["cargo"] };
        const string problem = "cargo was not found on PATH. The declared cargo packages await it.";
        var unreadStep = await unread.Step();

        // Act
        var blocked = await unreadStep.Observe(TestContext.Current.CancellationToken);
        var report = await StepRuns.Apply(allowElevation: true, StepRuns.Idle("externals", static () => { }), await pending.Step());

        // Assert
        blocked.Reason.ShouldBe(problem);
        report.Steps[1].Observed.Descriptions()[^1].ShouldBe($"read again what is not known yet: {problem}");
        report.Steps[1].Executions[^1].Outcome.ShouldBe(ChangeOutcome.Failed);
        report.Steps[1].Remaining.ShouldNotBeNull().Reason.ShouldBe(problem);
    }

    [Fact]
    public async Task A_run_that_denies_elevation_starts_no_sudo_although_the_step_allows_it()
    {
        // Arrange
        using PackageSetupScenario scenario = new("""{"cargo":["example=1.2.3"]}""", """ "prerequisites":{"apt":["snapd"]}""");

        // Act
        var report = await StepRuns.Apply(allowElevation: false, StepRuns.Idle("externals", static () => { }), await scenario.Step(allowElevation: true));

        // Assert
        report.Steps[1].Executions.Select(static change => change.Outcome).ShouldBe([ChangeOutcome.ElevationDenied, ChangeOutcome.Applied]);
        scenario.Host.Commands.ShouldNotContain(static command => command.StartsWith("sudo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Credentials_that_stay_cached_block_the_next_observation_before_a_program_of_the_account()
    {
        // Arrange
        using PackageSetupScenario scenario = new("""{"cargo":["example=1.2.3"]}""", """ "prerequisites":{"apt":["snapd"]}""");
        scenario.Host.Failing = "sudo -k";

        // Act
        var report = await StepRuns.Apply(allowElevation: true, StepRuns.Idle("externals", static () => { }), await scenario.Step());

        // Assert
        var remaining = report.Steps[1].Remaining.ShouldNotBeNull();
        remaining.Kind.ShouldBe(ObservationKind.Blocked);
        remaining.Reason.ShouldNotBeNull().ShouldContain("No other program of the account starts, because it could elevate with them.", StringComparison.Ordinal);
        scenario.Host.Commands.SkipWhile(static command => command != "sudo -k").ShouldNotContain(static command => command.Contains("cargo", StringComparison.Ordinal));
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_file_of_the_repository_that_another_account_can_change_blocks_the_step_before_a_program_runs()
    {
        // Arrange
        using var scenario = PackageSetupScenario.WithVendorSource();
        var step = await scenario.Step();
        File.SetUnixFileMode(scenario.KeyFile, File.GetUnixFileMode(scenario.KeyFile) | UnixFileMode.GroupWrite);

        // Act
        var observation = await step.Observe(TestContext.Current.CancellationToken);

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldStartWith("files/vendor.asc: This command can run programs through sudo", StringComparison.Ordinal);
        scenario.Host.Commands.ShouldBeEmpty();
    }
}
