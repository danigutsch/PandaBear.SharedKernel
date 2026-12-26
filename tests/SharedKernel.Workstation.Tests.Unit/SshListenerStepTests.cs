namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when <see cref="SshListenerStep"/> lets the SSH server listen.</summary>
[Trait(TestTraitNames.CapabilityName, "SshListener")]
public sealed class SshListenerStepTests
{
    private const string Listen = "check the settings of the SSH server and listen on port 2222 for example";
    private const string TurnOff = "turn the SSH listener off, because example has no authorized key";

    private static readonly string Entry = $"restrict ssh-ed25519 {SshKeys.Ed25519(1)} example\n";
    private static readonly string[] InstallAndReload =
    [
        "install /etc/ssh/sshd_config.d/10-hardening.conf",
        "install /etc/systemd/system/ssh.socket.d/10-port.conf",
        "install /etc/systemd/system/ssh.service.d/10-authorized-keys.conf",
        "reload systemd",
    ];

    [UnixFact]
    public async Task A_plan_reports_every_change_and_runs_nothing_elevated()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Descriptions().ShouldBe([.. InstallAndReload, Listen]);
        observation.PlannedChanges.ShouldAllSatisfy(static change => change.Privilege.ShouldBe(ChangePrivilege.Elevated));
        scenario.Privileged.Runs.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_apply_checks_the_settings_before_it_listens()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);

        // Act
        var report = await StepRun.Apply(scenario.Step());
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        scenario.Commands.ShouldBe(
        [
            "systemctl daemon-reload", "install -d -m 0755 -- /run/sshd", "sshd -t", "systemctl stop ssh.service ssh.socket",
            "systemctl enable --now ssh.socket",
        ]);
    }

    [UnixFact]
    public async Task The_installed_files_name_the_port_the_account_and_the_keys()
    {
        // Arrange
        using SshListenerScenario scenario = new();

        // Act
        _ = await StepRun.Apply(scenario.Step());

        // Assert
        var condition = $"[Unit]\nConditionFileNotEmpty={scenario.Home.Home}/.ssh/authorized_keys\n";
        scenario.System("etc/ssh/sshd_config.d/10-hardening.conf").ShouldBe("Port 2222\nPermitRootLogin no\nAllowUsers example\n");
        scenario.System("etc/systemd/system/ssh.service.d/10-authorized-keys.conf").ShouldBe(condition);
        scenario.System("etc/systemd/system/ssh.socket.d/10-port.conf").ShouldBe(
            condition + "\n[Socket]\nListenStream=\nListenStream=0.0.0.0:2222\nListenStream=[::]:2222\nBindIPv6Only=ipv6-only\n");
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData("# ssh-ed25519 KEY\n")]
    [InlineData("example\n")]
    [InlineData("ssh-ed25519\n")]
    [InlineData("ssh-ed25519 synthetic\n")]
    [InlineData("ssh-rsa KEY\n")]
    public async Task A_server_without_a_usable_key_is_turned_off(string keys)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(keys);
        using var scenario = SshListenerScenario.Running();
        scenario.WithKeys(keys.Replace("KEY", SshKeys.Ed25519(1), StringComparison.Ordinal));

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe([.. InstallAndReload, TurnOff]);
        scenario.Commands.ShouldBe(["systemctl daemon-reload", "systemctl disable --now ssh.service ssh.socket"]);
    }

    [UnixFact]
    public async Task A_settings_check_that_fails_leaves_the_server_as_it_was()
    {
        // Arrange
        using SshListenerScenario scenario = new() { Check = new ProcessOutput(255, string.Empty, "Bad configuration option: Example") };
        scenario.WithKeys(Entry);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldBe("error: sshd -t failed with exit code 255. Bad configuration option: Example");
        scenario.Commands[^1].ShouldBe("sshd -t");
    }

    [UnixFact]
    public async Task Earlier_unit_files_are_reloaded()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);
        _ = await StepRun.Apply(scenario.Step());
        scenario.NeedsReload = true;

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Descriptions().ShouldBe(["reload systemd", Listen]);
    }

    [UnixFact]
    public async Task Without_an_installed_server_only_its_files_are_prepared()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry).Without("usr/sbin/sshd");

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(InstallAndReload[..3]);
        scenario.Observer.Runs.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_system_file_that_others_can_write_to_is_installed_again()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step());
        var file = scenario.PathOf("etc/ssh/sshd_config.d/10-hardening.conf");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, File.GetUnixFileMode(file) | UnixFileMode.OtherWrite);
        }

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Descriptions().ShouldBe([InstallAndReload[0], InstallAndReload[3]]);
    }

    [UnixFact]
    public async Task A_host_without_systemd_blocks_the_step()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.Without("run/systemd/system");

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Reason.ShouldBe("systemd does not run on this host, and the SSH listener is a systemd socket.");
    }

    [UnixFact]
    public async Task Another_packaging_of_the_server_blocks_the_step()
    {
        // Arrange
        using SshListenerScenario scenario = new() { HasSocket = false };

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Reason.ShouldBe("systemd has no unit ssh.socket. The step needs the OpenSSH server of Debian or Ubuntu.");
    }

    [SymbolicLinkFact]
    public async Task A_link_in_the_place_of_the_keys_is_not_followed()
    {
        // Arrange
        using SshListenerScenario scenario = new();
        scenario.WithKeys(Entry);
        File.Move(scenario.Home.PathOf(".ssh/authorized_keys"), scenario.Home.PathOf("outside"));
        File.CreateSymbolicLink(scenario.Home.PathOf(".ssh/authorized_keys"), scenario.Home.PathOf("outside"));

        // Act
        var observation = await StepRun.Plan(scenario.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [Theory]
    [InlineData("/home/a%b")]
    [InlineData("/home/a\"b")]
    [InlineData("/home/a\nb")]
    [InlineData("/home/a ")]
    public void A_home_directory_that_a_unit_reads_in_another_way_is_refused(string home)
    {
        // Arrange
        Action render = () => SshListenerFiles.Render(new SshListenerDeclaration(2222, "example", "file"), string.Empty, home);

        // Act, Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldStartWith("The path of the home directory", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "example", "file", "port must be")]
    [InlineData(65536, "example", "file", "port must be")]
    [InlineData(22, "a b", "file", "account must be")]
    [InlineData(22, "-a", "file", "account must be")]
    [InlineData(22, "example", "../file", "hardening must be")]
    public void A_declaration_that_is_not_usable_is_refused(int port, string account, string hardening, string expected)
    {
        // Arrange
        SshListenerDeclaration declaration = new(port, account, hardening);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Fact]
    public void An_output_without_a_property_is_refused()
    {
        // Arrange
        Action parse = () => SshUnitState.Parse("ssh.socket", "LoadState=loaded\n");

        // Act, Assert
        parse.ShouldThrow<InvalidOperationException>().Message.ShouldBe("systemctl printed no ActiveState for ssh.socket.");
    }
}
