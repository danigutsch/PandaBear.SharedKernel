using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="WslJournalStep"/> limits the journal, and which limits a declaration may have.</summary>
[Trait(TestTraitNames.CapabilityName, "Wsl")]
[SupportedOSPlatform("linux")]
public sealed class WslJournalTests
{
    private const string Managed = "etc/systemd/journald.conf.d/90-sharedkernel-workstation.conf";
    private const string Receipt = "var/lib/sharedkernel-workstation/wsl-journal.accepted";
    private const string Restart = "systemctl restart systemd-journald.service";

    [LinuxFact]
    public async Task An_apply_installs_the_limits_restarts_journald_and_is_then_satisfied()
    {
        // Arrange
        using SystemScenario system = new();

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        system.Read(Managed).ShouldBe(
            "# Written by the wsl-journal step of SharedKernel.Workstation. Changes by hand are replaced.\n[Journal]\nMaxRetentionSec=30d\nSystemMaxUse=1G\n");
        system.Commands.ShouldBe(
            [$"install 0644 /{Managed}", Restart, "systemctl is-active --quiet systemd-journald.service", $"install 0644 /{Receipt}"]);
    }

    [LinuxFact]
    public async Task Limits_that_another_file_already_sets_need_no_change()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/systemd/journald.conf.d/10-example.conf", "[Journal]\nSystemMaxUse=1G\nMaxRetentionSec=30d\n");

        // Act
        var observation = await StepRun.Plan(system.Journal());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [LinuxFact]
    public async Task A_later_file_that_overrides_a_limit_restores_the_previous_state()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/systemd/journald.conf.d/99-example.conf", "[Journal]\nSystemMaxUse=8G\n");

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.Failure().ShouldContain("Another file of journald.conf.d that systemd reads later sets SystemMaxUse.", StringComparison.Ordinal);
        system.Read(Managed).ShouldBeNull();
        system.Read(Receipt).ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_limit_that_is_overridden_later_blocks_an_installed_file()
    {
        // Arrange
        using SystemScenario system = new();
        _ = await StepRun.Apply(system.Journal());
        system.Write("etc/systemd/journald.conf.d/99-example.conf", "[Journal]\nSystemMaxUse=8G\n");

        // Act
        var observation = await StepRun.Plan(system.Journal());

        // Assert
        observation.Reason.ShouldContain("sets SystemMaxUse. Remove it from that file first.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_restart_that_fails_restores_the_previous_state()
    {
        // Arrange
        using SystemScenario system = new();
        system.Fails = static command => command == Restart;

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.Failure().ShouldContain("The previous files were NOT restored completely, so check them: systemctl restart", StringComparison.Ordinal);
        system.Read(Managed).ShouldBeNull();
        system.Read(Receipt).ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_run_that_ended_before_the_restart_was_recorded_restarts_again()
    {
        // Arrange
        using SystemScenario system = new();
        _ = await StepRun.Apply(system.Journal());
        File.Delete(system.PathOf(Receipt));

        // Act
        var observation = await StepRun.Plan(system.Journal());

        // Assert
        observation.Descriptions().ShouldBe(["restart systemd-journald.service"]);
    }

    [LinuxFact]
    public async Task A_file_of_another_program_blocks_the_step_and_stays()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write(Managed, "[Journal]\nSystemMaxUse=2G\n");

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"Another program wrote /{Managed}. Move it away first.");
        system.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("SystemMaxFiles", "10", true)]
    [InlineData("SystemMaxFiles", "0", false)]
    [InlineData("RuntimeMaxFiles", "4294967296", false)]
    [InlineData("SystemMaxUse", "500M", true)]
    [InlineData("SystemMaxUse", "16777216T", false)]
    [InlineData("SystemMaxUse", "1G\n", false)]
    [InlineData("SystemMaxUse", "10%", false)]
    [InlineData("MaxFileSec", "2w", true)]
    [InlineData("MaxFileSec", "45", true)]
    [InlineData("MaxFileSec", "5min", true)]
    [InlineData("MaxFileSec", "6h", true)]
    [InlineData("MaxFileSec", "999999999999999999w", false)]
    [InlineData("MaxFileSec", "1month", false)]
    [InlineData("Storage", "none", false)]
    public void Only_positive_limits_that_systemd_can_hold_are_accepted(string name, string value, bool expected)
    {
        // Act
        var isValid = JournalLimits.IsValid(name, value);

        // Assert
        isValid.ShouldBe(expected);
    }

    [Fact]
    public void The_last_file_wins_and_a_continued_line_ends_with_its_file()
    {
        // Arrange
        const string output = """
            # /etc/systemd/journald.conf
            [Journal]
            SystemMaxUse=1G
            #SystemMaxUse=9G
            MaxFileSec=1\
            # /etc/systemd/journald.conf.d/10-example.conf
            SystemMaxUse=9G
            [Journal]
            SystemMaxUse = 2G
            SystemKeepFree=\
            3G
            [Other]
            SystemMaxUse=8G
            """;

        // Act
        var limits = JournalLimits.Parse(output);

        // Assert
        limits.ShouldBe(new Dictionary<string, string> { ["SystemMaxUse"] = "2G", ["SystemKeepFree"] = "3G" });
    }

    [LinuxTheory]
    [InlineData("etc/systemd")]
    [InlineData("etc/systemd/journald.conf.d")]
    public async Task A_directory_of_the_file_that_another_account_can_change_blocks_the_step(string directory)
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/systemd/journald.conf.d/10-example.conf", "[Journal]\n");
        File.SetUnixFileMode(system.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"/{directory} must be a directory of root, not a link, and neither its group nor others may write to it.");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("var/lib")]
    [InlineData("var/lib/sharedkernel-workstation")]
    public async Task A_directory_of_the_receipt_that_another_account_can_change_blocks_the_step(string directory)
    {
        // Arrange
        using SystemScenario system = new();
        system.Write(Receipt, string.Empty);
        File.SetUnixFileMode(system.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var report = await StepRun.Apply(system.Journal());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"/{directory} must be a directory of root, not a link, and neither its group nor others may write to it.");
        system.Commands.ShouldBeEmpty();
    }

    [Fact]
    public void A_declaration_without_limits_is_refused()
    {
        // Arrange
        Action create = static () => _ = new WslJournalStep(new WslDeclaration(), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("journal must have at least one limit.", StringComparison.Ordinal);
    }
}
