namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="EngineServerStep"/> offers the engine at its private socket, and what stops it before a change.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EngineServerStepTests
{
    private const string Enable = "enable --now podman.socket";
    private const string Restart = "restart podman.socket";
    private const string Disable = $"disable --now {EngineServerScenario.Forbidden}";

    [LinuxFact]
    public async Task An_apply_enables_the_socket_unit_of_podman_and_is_then_satisfied()
    {
        // Arrange
        EngineServerScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe([Enable]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [LinuxFact]
    public async Task A_plan_describes_the_changes_and_runs_nothing_that_changes()
    {
        // Arrange
        var host = new EngineServerScenario().WithUnit(EngineServerScenario.Forbidden, "enabled", isActive: true);

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(
            [$"stop and disable {EngineServerScenario.Forbidden}", $"offer the engine at {EngineServerScenario.Socket} with podman.socket"]);
        host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("enabled", true)]
    [InlineData("enabled", false)]
    [InlineData("enabled-runtime", false)]
    [InlineData("static", true)]
    public async Task A_forbidden_unit_that_runs_or_starts_by_itself_is_turned_off(string state, bool isActive)
    {
        // Arrange
        var host = EngineServerScenario.Serving().WithUnit(EngineServerScenario.Forbidden, state, isActive);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe([Disable]);
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData("disabled")]
    [InlineData("masked")]
    public async Task A_forbidden_unit_that_is_off_or_does_not_exist_needs_no_change(string state)
    {
        // Arrange
        var host = EngineServerScenario.Serving().WithUnit(EngineServerScenario.Forbidden, state, isActive: false);

        // Act, Assert
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [LinuxFact]
    public async Task A_forbidden_unit_that_stays_active_fails_the_change()
    {
        // Arrange
        var host = EngineServerScenario.Serving().WithUnit(EngineServerScenario.Forbidden, "enabled", isActive: true);
        host.Stuck = EngineServerScenario.Forbidden;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe($"error: {EngineServerScenario.Forbidden} is still active or enabled. Check which unit starts it.");
    }

    [LinuxTheory]
    [InlineData("example-relay.socket", "enabled", false)]
    [InlineData("example-off.timer example-relay.socket", "disabled", true)]
    public async Task A_forbidden_service_that_another_unit_can_start_blocks_the_step(string triggers, string state, bool isActive)
    {
        // Arrange
        var host = EngineServerScenario.Serving()
            .WithUnit("example-relay.socket", state, isActive)
            .WithUnit("example-off.timer", "disabled", isActive: false);
        host.Triggers = triggers;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe(
            $"example-relay.socket can start {EngineServerScenario.Forbidden}. Add example-relay.socket to forbiddenUnits, or change it by hand.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_forbidden_socket_is_turned_off_before_the_service_that_it_starts()
    {
        // Arrange
        var host = new EngineServerScenario
        {
            SocketEntry = true,
            ForbiddenUnits = [EngineServerScenario.Forbidden, "example-relay.socket"],
            Triggers = "example-relay.socket",
        }.WithUnit("podman.socket", "enabled", isActive: true)
            .WithUnit("example-relay.socket", "enabled", isActive: true)
            .WithUnit(EngineServerScenario.Forbidden, "static", isActive: true);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe(["disable --now example-relay.socket", Disable]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [LinuxFact]
    public async Task A_command_that_fails_is_reported()
    {
        // Arrange
        EngineServerScenario host = new() { Fails = Enable };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe($"error: systemctl --user {Enable} failed with exit code 1. Job failed.");
    }

    [LinuxFact]
    public async Task A_socket_unit_that_does_not_stay_active_fails_the_change()
    {
        // Arrange
        EngineServerScenario host = new() { Stuck = "podman.socket" };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: podman.socket did not stay active. See journalctl --user --unit podman.socket.");
    }

    [LinuxFact]
    public async Task A_socket_that_disappeared_is_opened_again_by_a_restart()
    {
        // Arrange
        var host = EngineServerScenario.Serving();
        host.SocketEntry = null;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe([Restart]);
    }

    [LinuxFact]
    public async Task Another_file_in_the_place_of_the_socket_fails_the_change()
    {
        // Arrange
        var host = EngineServerScenario.Serving();
        host.SocketEntry = false;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe($"error: {EngineServerScenario.Socket} is not a socket. Check it and remove it first.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_regular_file_on_the_disk_is_not_taken_for_the_socket()
    {
        // Arrange
        using HomeScenario home = new();
        _ = home.WithInstalled("run/podman/podman.sock", "text");
        var runtime = home.PathOf("run");
        EngineServerScenario host = new() { Listen = $"Listen={runtime}/podman/podman.sock (Stream)" };
        EngineServerStep step = new(new EngineServerDeclaration(), runtime, host.Runner) { IsRoot = false };

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldEndWith("is not a socket. Check it and remove it first.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Root_is_refused_before_a_command()
    {
        // Arrange
        EngineServerScenario host = new() { IsRoot = true };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("The engine is served by an ordinary account, not by root.");
        host.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Without_podman_the_step_is_blocked()
    {
        // Arrange
        EngineServerScenario host = new() { HasPodman = false };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("The user manager has no podman.socket. Install Podman first.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("Listen=/run/example.sock (Stream)")]
    [InlineData($"Listen={EngineServerScenario.Socket} (Stream)\nListen=192.0.2.1:2375 (Stream)")]
    public async Task A_socket_unit_that_listens_elsewhere_blocks_the_step(string listen)
    {
        // Arrange
        var host = EngineServerScenario.Serving();
        host.Listen = listen;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"podman.socket must listen only at {EngineServerScenario.Socket}.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("run")]
    public async Task Without_an_absolute_runtime_directory_the_step_is_blocked(string? runtime)
    {
        // Arrange
        EngineServerScenario host = new();
        EngineServerStep step = new(new EngineServerDeclaration(), runtime, host.Runner) { IsRoot = false };

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("XDG_RUNTIME_DIR is not set, so the account has no systemd user manager.");
    }

    [Theory]
    [InlineData("--now")]
    [InlineData("example relay.service")]
    [InlineData("../example.service")]
    [InlineData("podman.socket")]
    [InlineData("podman.service")]
    [InlineData("podman")]
    [InlineData("example-relay")]
    [InlineData("example-relay.conf")]
    [InlineData("example-relay.Service")]
    [InlineData(".service")]
    public void A_forbidden_unit_with_an_unsafe_name_without_a_suffix_or_of_podman_is_refused(string unit)
    {
        // Arrange
        EngineServerDeclaration declaration = new([unit]);
        Action create = () => _ = new EngineServerStep(declaration, null, ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("forbiddenUnits", StringComparison.Ordinal);
    }
}
