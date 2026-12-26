using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that <see cref="SshListenerStep"/> never leaves a host with settings or units that no server accepted.</summary>
[Trait(TestTraitNames.CapabilityName, "SshListener")]
[SupportedOSPlatform("linux")]
public sealed class SshListenerRecoveryTests
{
    private const string Restored = "The previous files and units were restored.";

    private static readonly string Entry = $"ssh-ed25519 {SshKeys.Ed25519(1)} example\n";
    private static readonly ProcessOutput Refused = new(255, string.Empty, "Bad configuration option: Example");

    [LinuxFact]
    public async Task Settings_that_the_server_refuses_are_not_installed_and_stay_planned()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Fail = static command => command.StartsWith("sshd -t", StringComparison.Ordinal) ? Refused : null;

        // Act
        var report = await StepRun.Apply(scenario.Step());
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        report.Failure()!.ShouldContain("Bad configuration option: Example", StringComparison.Ordinal);
        scenario.Commands[^1].ShouldStartWith("sshd -t -f ", StringComparison.Ordinal);
        File.Exists(scenario.PathOf(SshListenerScenario.Settings)).ShouldBeFalse();
        observation.Kind.ShouldNotBe(ObservationKind.Satisfied);
    }

    [LinuxFact]
    public async Task Settings_that_fail_only_beside_the_other_ones_give_way_to_the_previous_files()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);
        _ = await StepRun.Apply(scenario.Step());
        var settings = scenario.System(SshListenerScenario.Settings);
        var socket = scenario.System(SshListenerScenario.SocketSettings);
        scenario.WithSource("MaxAuthTries 2\n").Fail = static command => command == "sshd -t" ? Refused : null;

        // Act
        var report = await StepRun.Apply(scenario.Step(port: 2223));

        // Assert
        report.Failure()!.ShouldEndWith(Restored, StringComparison.Ordinal);
        scenario.System(SshListenerScenario.Settings).ShouldBe(settings);
        scenario.System(SshListenerScenario.SocketSettings).ShouldBe(socket);
        scenario.Active.ShouldBe(["ssh.socket"]);
    }

    [LinuxFact]
    public async Task Installed_files_that_no_server_started_with_stay_planned()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);
        _ = await StepRun.Apply(scenario.Step());
        scenario.Without("var/lib/sharedkernel-workstation/ssh-listener.accepted");

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Descriptions().ShouldBe(["check the settings of the SSH server and listen on port 2222 for example"]);
    }

    [LinuxFact]
    public async Task A_port_that_is_taken_brings_the_previous_listener_back()
    {
        // Arrange
        using var scenario = SshListenerScenario.Running("ssh.service");
        scenario.WithKeys(Entry).Fail = static command => command == "systemctl enable --now ssh.socket" ? new ProcessOutput(1, string.Empty, "Address already in use") : null;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldBe($"error: systemctl enable --now ssh.socket failed with exit code 1. Address already in use. {Restored}");
        scenario.Active.ShouldBe(["ssh.service"]);
        scenario.Enabled.ShouldBe(["ssh.service"]);
        File.Exists(scenario.PathOf(SshListenerScenario.Settings)).ShouldBeFalse();
        File.Exists(scenario.PathOf(SshListenerScenario.SocketSettings)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_restore_that_fails_is_reported_beside_the_first_failure()
    {
        // Arrange
        using var scenario = SshListenerScenario.Running();
        scenario.WithKeys(Entry).Fail = static command => command switch
        {
            "systemctl enable --now ssh.socket" => new ProcessOutput(1, string.Empty, "Address already in use"),
            "systemctl start ssh.socket" => new ProcessOutput(1, string.Empty, "Still in use"),
            _ => null,
        };

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure()!.ShouldContain("Address already in use", StringComparison.Ordinal);
        report.Failure()!.ShouldContain("NOT restored completely", StringComparison.Ordinal);
        report.Failure()!.ShouldEndWith("systemctl start ssh.socket failed with exit code 1. Still in use", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_canceled_apply_waits_for_the_running_command_and_brings_the_previous_listener_back()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using var scenario = SshListenerScenario.Running();
        scenario.WithKeys(Entry).Fail = command =>
        {
            if (command.StartsWith("systemctl stop", StringComparison.Ordinal))
            {
                cancellation.Cancel();
            }

            return null;
        };
        Func<Task> apply = async () => await new ConvergenceRun([scenario.Step()]).Run(apply: true, static (_, _) => true, cancellation.Token);

        // Act
        await apply.ShouldThrow<OperationCanceledException>();

        // Assert
        scenario.Interrupted.ShouldBeEmpty();
        scenario.Active.ShouldBe(["ssh.socket"]);
        File.Exists(scenario.PathOf(SshListenerScenario.Settings)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_command_that_does_not_end_is_given_up_and_the_previous_state_comes_back()
    {
        // Arrange
        using var scenario = SshListenerScenario.Running();
        scenario.CommandLimit = TimeSpan.FromMilliseconds(400);
        scenario.WithKeys(Entry).Hangs = static command => command == "systemctl enable --now ssh.socket";

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldBe(
            "error: systemctl enable --now ssh.socket did not finish within 0.4 seconds. The previous files and units were restored while that command may still have been running, so check the SSH server before you close this session.");
        scenario.Active.ShouldBe(["ssh.socket"]);
        File.Exists(scenario.PathOf(SshListenerScenario.Settings)).ShouldBeFalse();
    }

    [Fact]
    public void The_longest_cancellation_covers_a_command_and_the_restore()
    {
        // Act
        var longest = SshListenerStep.LongestCancellation;

        // Assert
        SshListenerPrograms.DefaultLimit.ShouldBe(TimeSpan.FromMinutes(2));
        longest.ShouldBe(TimeSpan.FromMinutes(6));
    }

    [LinuxFact]
    public async Task A_restore_whose_commands_do_not_end_is_given_up_too()
    {
        // Arrange
        var isRestoring = false;
        using var scenario = SshListenerScenario.Running();
        scenario.CommandLimit = TimeSpan.FromMilliseconds(400);
        scenario.WithKeys(Entry).Hangs = command => isRestoring && command.StartsWith("systemctl", StringComparison.Ordinal);
        scenario.Fail = command =>
        {
            isRestoring |= command == "systemctl enable --now ssh.socket";
            return isRestoring ? new ProcessOutput(1, string.Empty, "Address already in use") : null;
        };

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure()!.ShouldContain("NOT restored completely", StringComparison.Ordinal);
        report.Failure()!.ShouldContain("systemctl daemon-reload did not finish within 0.1 seconds.", StringComparison.Ordinal);
        report.Failure()!.ShouldEndWith("The time for the restore ran out.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_file_of_another_program_is_kept_beside_the_installed_one()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Write(SshListenerScenario.Settings, "PermitRootLogin no\n");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions()[0].ShouldContain(
            "keep the present file, which another program wrote, as /etc/ssh/sshd_config.d/10-hardening.conf.before-workstation", StringComparison.Ordinal);
        scenario.System(SshListenerScenario.Settings + ".before-workstation").ShouldBe("PermitRootLogin no\n");
    }

    [LinuxFact]
    public async Task A_failed_apply_puts_the_file_of_another_program_back()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Write(SshListenerScenario.Settings, "PermitRootLogin no\n");
        scenario.Fail = static command => command == "sshd -t" ? Refused : null;

        // Act
        _ = await StepRun.Apply(scenario.Step());

        // Assert
        scenario.System(SshListenerScenario.Settings).ShouldBe("PermitRootLogin no\n");
        File.Exists(scenario.PathOf(SshListenerScenario.Settings + ".before-workstation")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_second_file_of_another_program_blocks_the_step()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry)
            .Write(SshListenerScenario.Settings, "PermitRootLogin no\n")
            .Write(SshListenerScenario.Settings + ".before-workstation", "Port 22\n");

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason!.ShouldContain("already exists. Move one of them away.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("0:4\n")]
    [InlineData("1000:0\n")]
    public async Task A_foreign_settings_file_of_another_owner_or_group_blocks_the_step(string ownership)
    {
        // Arrange
        using SshListenerScenario scenario = new() { Ownership = ownership };
        scenario.WithKeys(Entry).Write(SshListenerScenario.Settings, "Port 22\n");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason!.ShouldContain($"/{SshListenerScenario.Settings} must belong to root and its group", StringComparison.Ordinal);
        scenario.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("etc/ssh")]
    [InlineData("etc/ssh/sshd_config.d")]
    [InlineData("etc/systemd/system/ssh.socket.d")]
    [InlineData("var/lib")]
    [InlineData("var/lib/sharedkernel-workstation")]
    public async Task A_directory_of_a_settings_file_or_the_receipt_that_another_account_can_change_blocks_the_step(string directory)
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Write($"{directory}/example", string.Empty);
        File.SetUnixFileMode(scenario.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"/{directory} must be a directory of root, not a link, and neither its group nor others may write to it.");
        scenario.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_settings_directory_that_is_a_link_blocks_the_step()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Write("etc/other/example", string.Empty);
        Directory.CreateSymbolicLink(scenario.PathOf("etc/ssh"), scenario.PathOf("etc/other"));

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("/etc/ssh must be a directory of root, not a link, and neither its group nor others may write to it.");
        scenario.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_system_file_that_changed_after_it_was_read_is_kept()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        InterferingStep step = new(scenario.WithKeys(Entry).Step(), () => scenario.Write(SshListenerScenario.Settings, "Port 22\n"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure()!.ShouldContain("changed after it was read, and was kept", StringComparison.Ordinal);
        scenario.System(SshListenerScenario.Settings).ShouldBe("Port 22\n");
    }
}
