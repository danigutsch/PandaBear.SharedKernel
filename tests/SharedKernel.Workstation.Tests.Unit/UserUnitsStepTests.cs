namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="UserUnitsStep"/> converges systemd user units.</summary>
[Trait(TestTraitNames.CapabilityName, "UserUnits")]
public sealed class UserUnitsStepTests
{
    private const string Timer = "example.timer";
    private const string Service = "example.service";

    [Fact]
    public async Task Units_that_run_from_current_files_need_no_change()
    {
        // Arrange
        var manager = new FakeUserManager().With(Timer, FakeUserManager.Running).With(Service, "LoadState=loaded\nUnitFileState=static\nActiveState=inactive\nNeedDaemonReload=no");
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer], [Service]), manager.Runner);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [Theory]
    [InlineData("LoadState=loaded\nUnitFileState=disabled\nActiveState=active\nNeedDaemonReload=no")]
    [InlineData("LoadState=loaded\nUnitFileState=enabled\nActiveState=inactive\nNeedDaemonReload=no")]
    [InlineData("LoadState=loaded\nUnitFileState=enabled\nActiveState=active\nNeedDaemonReload=yes")]
    [InlineData("LoadState=not-found\nUnitFileState=\nActiveState=inactive\nNeedDaemonReload=no")]
    public async Task A_unit_that_is_not_enabled_active_and_current_is_planned_without_a_change(string properties)
    {
        // Arrange
        var manager = new FakeUserManager().With(Timer, properties);
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer]), manager.Runner);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Descriptions().ShouldBe(["reload the user manager", $"enable and start {Timer}"]);
        manager.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_reloads_first_and_starts_only_the_pending_units()
    {
        // Arrange
        var manager = new FakeUserManager()
            .With(Timer, "LoadState=loaded\nUnitFileState=disabled\nActiveState=inactive\nNeedDaemonReload=no")
            .With("other.timer", FakeUserManager.Running)
            .With(Service, "LoadState=loaded\nUnitFileState=static\nActiveState=inactive\nNeedDaemonReload=yes");
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer, "other.timer"], [Service]), manager.Runner);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        manager.Changes.ShouldBe(["daemon-reload", $"enable --now {Timer}"]);
    }

    [Fact]
    public async Task A_definition_that_stays_stale_after_the_reload_stops_the_start()
    {
        // Arrange
        var manager = new FakeUserManager().With(Service, "LoadState=not-found\nNeedDaemonReload=no");
        manager.OnReload = static _ => { };
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer], [Service]), manager.Runner);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Failure().ShouldBe($"error: After the reload the user manager still has no current definition of {Service}.");
        manager.Changes.ShouldBe(["daemon-reload"]);
    }

    [Fact]
    public async Task A_failed_start_is_reported_with_its_first_error_line()
    {
        // Arrange
        FakeUserManager manager = new() { Start = new ProcessOutput(5, string.Empty, "\nUnit is masked.\nMore.") };
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer]), manager.Runner);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe($"error: systemctl --user enable --now {Timer} failed with exit code 5. Unit is masked.");
    }

    [Fact]
    public async Task A_state_that_cannot_be_read_blocks_the_step()
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(1, string.Empty, "Failed to connect to bus"));
        UserUnitsStep step = new(new UserUnitsDeclaration([Timer]), runner);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason.ShouldBe($"systemctl --user show {Timer} failed with exit code 1. Failed to connect to bus");
    }

    [Theory]
    [InlineData("--now")]
    [InlineData("a b.service")]
    [InlineData("*.service")]
    [InlineData("../a.service")]
    [InlineData("")]
    public void A_name_that_systemctl_could_read_as_something_else_is_refused(string name)
    {
        // Arrange
        Action create = () => _ = new UserUnitsStep(new UserUnitsDeclaration([name]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("units[0] must be the name of a unit", StringComparison.Ordinal);
    }
}
