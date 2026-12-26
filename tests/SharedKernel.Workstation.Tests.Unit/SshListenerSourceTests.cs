using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which files <see cref="SshListenerStep"/> trusts, and when it cannot tell who may log in.</summary>
[Trait(TestTraitNames.CapabilityName, "SshListener")]
[SupportedOSPlatform("linux")]
public sealed class SshListenerSourceTests
{
    private static readonly string Entry = $"ssh-ed25519 {SshKeys.Ed25519(1)} example\n";

    [LinuxTheory]
    [InlineData("", UnixFileMode.GroupWrite)]
    [InlineData("", UnixFileMode.OtherWrite)]
    [InlineData("ssh", UnixFileMode.GroupWrite)]
    [InlineData("ssh/hardening.conf", UnixFileMode.GroupWrite)]
    [InlineData("ssh/hardening.conf", UnixFileMode.OtherWrite)]
    public async Task Settings_that_another_account_can_change_are_not_installed(string path, UnixFileMode added)
    {
        // Arrange
        using SshListenerScenario scenario = new();
        var entry = Path.Join(scenario.Home.Assets, path);
        File.SetUnixFileMode(entry, File.GetUnixFileMode(entry) | added);

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason!.ShouldContain("neither its group nor others may write to it", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Settings_behind_a_link_are_not_installed()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        var directory = Path.Join(scenario.Home.Assets, "ssh");
        Directory.Move(directory, scenario.Home.PathOf("moved"));
        Directory.CreateSymbolicLink(directory, scenario.Home.PathOf("moved"));

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [LinuxFact]
    public async Task Settings_over_the_limit_are_not_installed()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithSource(new string('#', (64 * 1024) + 1));

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Reason.ShouldBe("ssh/hardening.conf is larger than 64 KiB.");
    }

    [LinuxFact]
    public async Task A_plan_prints_the_digest_of_each_file_that_it_installs()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        var plan = await StepRun.Plan(scenario.Step());

        // Act
        _ = await StepRun.Apply(scenario.Step());

        // Assert
        string[] paths = [SshListenerScenario.Settings, SshListenerScenario.SocketSettings];
        paths.ShouldAllSatisfy(path => plan.Descriptions()[0].ShouldContain(
            $"install /{path} (SHA-256 {AuthorizedKeysText.Digest(File.ReadAllBytes(scenario.PathOf(path)))})", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("relative")]
    [InlineData("shared")]
    public async Task A_change_without_a_private_runtime_directory_is_blocked(string? kind)
    {
        // Arrange
        using SshListenerScenario scenario = new();
        if (kind == "shared")
        {
            File.SetUnixFileMode(scenario.RuntimeDirectory!, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherExecute);
        }
        else
        {
            scenario.RuntimeDirectory = kind;
        }

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason!.ShouldStartWith("XDG_RUNTIME_DIR must", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("run/user*")]
    [InlineData("run/user#")]
    public async Task A_runtime_directory_that_sshd_reads_in_another_way_is_refused(string path)
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.RuntimeDirectory = Directory.CreateDirectory(scenario.PathOf(path), HomeFileModes.OwnerOnlyDirectory).FullName;

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Reason!.ShouldContain("a character that sshd reads in another way", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task The_server_checks_the_new_settings_together_with_the_main_ones()
    {
        // Arrange
        using SshListenerScenario scenario = new();

        // Act
        _ = await StepRun.Apply(scenario.Step());

        // Assert
        var lines = scenario.Checked!.Split('\n');
        lines[0].ShouldStartWith($"Include \"{scenario.RuntimeDirectory}/workstation-", StringComparison.Ordinal);
        lines[1..].ShouldBe(["Include /etc/ssh/sshd_config", string.Empty]);
    }

    [LinuxFact]
    public async Task Root_copies_files_only_from_the_private_runtime_directory_which_is_empty_afterwards()
    {
        // Arrange
        using SshListenerScenario scenario = new();

        // Act
        _ = await StepRun.Apply(scenario.Step());

        // Assert
        var copies = scenario.Privileged.Runs.Where(static run => run.Arguments is ["-D", ..]).Select(static run => run.Arguments[^2]).ToArray();
        copies.ShouldNotBeEmpty();
        copies.ShouldAllSatisfy(path => path.ShouldStartWith(scenario.RuntimeDirectory + "/", StringComparison.Ordinal));
        Directory.GetFileSystemEntries(scenario.RuntimeDirectory!).ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("AuthorizedKeysFile /etc/ssh/keys/%u")]
    [InlineData("  authorizedkeysfile=.ssh/authorized_keys /etc/ssh/keys/%u")]
    [InlineData("AuthorizedKeysCommand /usr/local/bin/keys")]
    [InlineData("TrustedUserCAKeys /etc/ssh/ca.pub")]
    [InlineData("Include /srv/ssh/*.conf")]
    public async Task A_login_that_the_step_does_not_recognise_keeps_a_working_listener(string setting)
    {
        // Arrange
        using var scenario = SshListenerScenario.Running();
        scenario.Write("etc/ssh/sshd_config", $"Include /etc/ssh/sshd_config.d/*.conf\n{setting}\n");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.Steps[0].Observed.Reason!.ShouldContain("may log in another way that this step does not recognise. Nothing was changed.", StringComparison.Ordinal);
        scenario.Privileged.Runs.ShouldBeEmpty();
        scenario.Active.ShouldBe(["ssh.socket"]);
    }

    [UnprivilegedUnixFact]
    public async Task Settings_that_the_account_cannot_read_keep_a_working_listener()
    {
        // Arrange
        const string DropIn = "etc/ssh/sshd_config.d/20-example.conf";
        using var scenario = SshListenerScenario.Running();
        scenario.Write(DropIn, string.Empty);
        File.SetUnixFileMode(scenario.PathOf(DropIn), UnixFileMode.None);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason!.ShouldContain("another login cannot be ruled out", StringComparison.Ordinal);
        report.Steps[0].Observed.Reason!.ShouldEndWith("Add a key to .ssh/authorized_keys first.", StringComparison.Ordinal);
        scenario.Privileged.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Another_login_does_not_matter_when_nothing_would_change()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step());
        scenario.Write("etc/ssh/sshd_config", "TrustedUserCAKeys /etc/ssh/ca.pub\n");

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [LinuxFact]
    public async Task A_key_in_the_second_file_keeps_a_working_listener()
    {
        // Arrange
        using var scenario = SshListenerScenario.Running();
        scenario.WithKeys(Entry, "authorized_keys2");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason!.ShouldContain(".ssh/authorized_keys2 is not empty", StringComparison.Ordinal);
        scenario.Privileged.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_settings_of_the_distribution_do_not_count_as_another_login()
    {
        // Arrange
        using var scenario = SshListenerScenario.Running();
        scenario.Write("etc/ssh/sshd_config", "Include /etc/ssh/sshd_config.d/*.conf\n#AuthorizedKeysFile /other\nAuthorizedKeysFile .ssh/authorized_keys .ssh/authorized_keys2\nAuthorizedKeysCommand none\n");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Active.ShouldBeEmpty();
    }
}
