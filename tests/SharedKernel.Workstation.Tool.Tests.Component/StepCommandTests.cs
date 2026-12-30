using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the exit codes and the output of the plan and apply commands.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class StepCommandTests
{
    private const string Units = "\"userUnits\": { \"units\": [\"example.timer\"] }";
    private const string Power = """ "acPower": { "standbySeconds": 0, "hibernateSeconds": 0, "markerKey": "SOFTWARE\\Example\\Marker" } """;
    private const string LoopbackOrder = """ "loopbackOrder": { "preferIpv4": true } """;
    private const string Firewall = """
        "hyperVFirewall": { "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444", "remoteAddresses": ["198.51.100.0/24"],
          "rules": [{ "name": "example-web", "displayName": "Example web", "protocol": "TCP", "port": "8443" }], "localAddressCommand": ["C:\\Example\\overlay.exe"] }
        """;

    private static readonly ProcessOutput Running = new(0, "UnitFileState=enabled\nActiveState=active\nNeedDaemonReload=no");
    private static readonly ProcessOutput Stopped = new(0, "UnitFileState=disabled\nActiveState=inactive\nNeedDaemonReload=no");

    [Fact]
    public async Task A_plan_of_a_host_that_matches_succeeds()
    {
        // Arrange
        using WorkstationHarness harness = new(Units, static _ => Running);

        // Act
        var run = await harness.Run("units", "plan");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("units: nothing to change\n");
    }

    [Fact]
    public async Task A_plan_with_pending_changes_exits_1_and_changes_nothing()
    {
        // Arrange
        using WorkstationHarness harness = new(Units, static _ => Stopped);

        // Act
        var run = await harness.Run("units", "plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldBe("units: would reload the user manager\nunits: would enable and start example.timer\n");
        run.Error.ShouldBeEmpty();
        harness.Commands.ShouldAllSatisfy(static command => command.ShouldContain(" show ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_apply_that_converges_succeeds()
    {
        // Arrange
        var isStarted = false;
        using WorkstationHarness harness = new(Units, run =>
        {
            isStarted |= run.Arguments.Contains("enable");
            return isStarted ? Running : Stopped;
        });

        // Act
        var run = await harness.Run("units", "apply");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("units: reload the user manager\nunits: enable and start example.timer\n");
    }

    [Fact]
    public async Task An_apply_after_which_the_host_still_differs_exits_1()
    {
        // Arrange
        using WorkstationHarness harness = new(Units, static _ => Stopped);

        // Act
        var run = await harness.Run("units", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("units: still needs to enable and start example.timer", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_state_that_cannot_be_read_exits_2_with_escaped_control_characters()
    {
        // Arrange
        using WorkstationHarness harness = new(Units, static _ => throw new InvalidOperationException("no \u001b bus"));

        // Act
        var run = await harness.Run("units", "plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith("units: no ", StringComparison.Ordinal);
        run.Error.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("units", "userUnits", false)]
    [InlineData("power", "acPower", true)]
    [InlineData("hyperv-firewall", "hyperVFirewall", true)]
    [InlineData("loopback-order", "loopbackOrder", true)]
    [InlineData("dynamic-ports", "dynamicPorts", true)]
    [InlineData("tailscale", "tailscale", true)]
    [InlineData("fonts", "fonts", true)]
    [InlineData("wsl-boot", "wslBoot", true)]
    [InlineData("ufw", "ufw", false)]
    [InlineData("lan-route", "lanRoute", false)]
    [InlineData("libvirt-network", "libvirtNetworks", false)]
    [InlineData("home-files", "homeFiles", false)]
    [InlineData("ssh-client", "sshClient", false)]
    [InlineData("authorized-keys", "authorizedKeys", false)]
    [InlineData("ssh-listener", "sshListener", false)]
    [InlineData("remote", "remote", false)]
    public async Task A_missing_section_exits_2(string command, string section, bool isWindows)
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = isWindows };
        string[] options = command switch
        {
            "hyperv-firewall" or "wsl-boot" => ["--distribution", "Example"],
            "authorized-keys" => ["--device", "desk"],
            _ => [],
        };

        // Act
        var run = await harness.Run([command, "plan", .. options]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $".config/sharedkernel-workstation.json has no {section} section, which this command needs.");
    }

    [Theory]
    [InlineData("units", true, "This command needs Linux.")]
    [InlineData("ufw", true, "This command needs Linux.")]
    [InlineData("lan-route", true, "This command needs Linux.")]
    [InlineData("libvirt-network", true, "This command needs Linux.")]
    [InlineData("ssh-client", true, "This command needs Linux or macOS.")]
    [InlineData("remote", true, "This command needs Linux or macOS.")]
    [InlineData("authorized-keys", true, "This command needs Linux.")]
    [InlineData("ssh-listener", true, "This command needs Linux.")]
    [InlineData("power", false, "This command needs Windows.")]
    [InlineData("hyperv-firewall", false, "This command needs Windows.")]
    [InlineData("loopback-order", false, "This command needs Windows.")]
    [InlineData("dynamic-ports", false, "This command needs Windows.")]
    [InlineData("tailscale", false, "This command needs Windows.")]
    [InlineData("fonts", false, "This command needs Windows.")]
    [InlineData("wsl-boot", false, "This command needs Windows.")]
    public async Task Another_operating_system_exits_2(string command, bool isWindows, string message)
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = isWindows };
        string[] options = command switch
        {
            "hyperv-firewall" or "wsl-boot" => ["--distribution", "Example"],
            "authorized-keys" => ["--device", "desk"],
            _ => [],
        };

        // Act
        var run = await harness.Run([command, "apply", .. options]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
    }

    [Theory]
    [InlineData(true, ToolExitCodes.Success)]
    [InlineData(false, ToolExitCodes.NoResult)]
    public async Task A_power_apply_changes_the_scheme_only_in_an_elevated_process(bool isElevated, int exitCode)
    {
        // Arrange
        FakePowerStore store = new();
        using WorkstationHarness harness = new(Power) { IsWindows = true, IsElevated = isElevated, PowerStore = store };

        // Act
        var run = await harness.Run("power", "apply");

        // Assert
        run.ExitCode.ShouldBe(exitCode, run.Error);
        store.IsActivated.ShouldBe(isElevated);
    }

    [LinuxTheory]
    [InlineData("converge plan")]
    [InlineData("converge apply")]
    [InlineData("converge plan", true)]
    [InlineData("units plan")]
    [InlineData("units apply")]
    [InlineData("power plan", true)]
    [InlineData("power apply", true)]
    [InlineData("hyperv-firewall plan --distribution Example", true)]
    [InlineData("hyperv-firewall apply --distribution Example", true)]
    [InlineData("loopback-order plan", true)]
    [InlineData("loopback-order apply", true)]
    [InlineData("dynamic-ports plan", true)]
    [InlineData("dynamic-ports apply", true)]
    [InlineData("tailscale plan", true)]
    [InlineData("tailscale apply", true)]
    [InlineData("fonts plan", true)]
    [InlineData("fonts apply", true)]
    [InlineData("wsl-boot plan --distribution Example", true)]
    [InlineData("wsl-boot apply --distribution Example", true)]
    [InlineData("ufw plan")]
    [InlineData("lan-route plan")]
    [InlineData("libvirt-network plan")]
    [InlineData("home-files plan")]
    [InlineData("home-files apply")]
    [InlineData("private-files plan")]
    [InlineData("private-files status --revision one")]
    [InlineData("ssh-client plan")]
    [InlineData("authorized-keys plan --device desk")]
    [InlineData("ssh-listener plan")]
    [InlineData("engine server plan")]
    [InlineData("engine server apply")]
    [InlineData("engine client plan")]
    [InlineData("engine client apply")]
    [InlineData("engine local plan")]
    [InlineData("engine local apply")]
    [InlineData("wsl conf plan")]
    [InlineData("wsl journal plan")]
    [InlineData("wsl health")]
    [InlineData("wsl health --notify")]
    [InlineData("system-files plan")]
    [InlineData("dconf plan")]
    [InlineData("dconf apply")]
    [InlineData("account plan")]
    [InlineData("systemd-dropins plan")]
    [InlineData("marker-files plan")]
    [InlineData("cpu-packages plan")]
    [InlineData("podman prune")]
    [InlineData("podman prune --force")]
    [InlineData("gh-bridge -- pr list")]
    [SupportedOSPlatform("linux")]
    public async Task Every_command_refuses_a_configuration_that_another_account_can_change(string commandLine, bool isWindows = false)
    {
        // Arrange
        FakePowerStore store = new();
        using WorkstationHarness harness = new(string.Join(',', Units, Power, Firewall, WorkstationHarness.GitHubSection)) { IsWindows = isWindows, PowerStore = store };
        File.SetUnixFileMode(Path.Join(harness.Root, ".config"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite);

        // Act
        var run = await harness.Run(ToolReadme.Arguments(commandLine));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith(
            ".config/sharedkernel-workstation.json decides which programs run, what an elevated command does, or where a secret goes, so .config must belong",
            StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
        harness.Replacements.ShouldBeEmpty();
        store.IsActivated.ShouldBeFalse();
    }

    [Fact]
    public async Task A_loopback_order_apply_writes_nothing_in_a_process_that_is_not_elevated()
    {
        // Arrange
        using WorkstationHarness harness = new(LoopbackOrder, static run => run.Arguments.Contains("store=active")
            ? new ProcessOutput(0, "50 0 ::1/128\n40 1 ::/0\n35 4 ::ffff:0:0/96\n30 2 2002::/16\n5 5 2001::/32\n3 13 fc00::/7\n1 12 3ffe::/16\n1 11 fec0::/10\n1 3 ::/96\n")
            : new ProcessOutput(0, "\n"))
        {
            IsWindows = true,
        };

        // Act
        var run = await harness.Run("loopback-order", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("Elevation was not authorized for this change.", StringComparison.Ordinal);
        harness.Commands.ShouldNotBeEmpty();
        harness.Commands.ShouldAllSatisfy(static command => command.ShouldContain(" show prefixpolicies ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_dynamic_ports_apply_writes_nothing_in_a_process_that_is_not_elevated()
    {
        // Arrange
        using WorkstationHarness harness = new(
            """ "dynamicPorts": { "start": 49152, "count": 16384 } """,
            static _ => new ProcessOutput(0, "Start Port : 1024\nNumber of Ports : 13977\n"))
        {
            IsWindows = true,
        };

        // Act
        var run = await harness.Run("dynamic-ports", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("Elevation was not authorized for this change.", StringComparison.Ordinal);
        harness.Commands.ShouldNotBeEmpty();
        harness.Commands.ShouldAllSatisfy(static command => command.ShouldContain(" show dynamicportrange ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_tailscale_apply_needs_no_elevated_process()
    {
        // Arrange
        var mode = "false";
        using WorkstationHarness harness = new(
            """ "tailscale": { "unattended": true } """,
            run =>
            {
                mode = run.Arguments.Contains("set") ? "true" : mode;
                return new ProcessOutput(0, mode + "\n");
            })
        {
            IsWindows = true,
        };

        // Act
        var run = await harness.Run("tailscale", "apply");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        harness.Commands.Count(static command => command.EndsWith(" set --unattended", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task A_fonts_apply_registers_the_declared_file()
    {
        // Arrange
        using WorkstationHarness harness = new(""" "fonts": { "files": ["fonts/Example.ttf"] } """) { IsWindows = true };
        harness.Write("fonts/Example.ttf", string.Empty);

        // Act
        var run = await harness.Run("fonts", "apply");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldBe("fonts: register the font fonts/Example.ttf\n");
        harness.Fonts.Entries["Example (TrueType)"].ShouldBe(Path.Join(harness.Root, "fonts", "Example.ttf"));
    }

    [Theory]
    [InlineData(true, ToolExitCodes.Success)]
    [InlineData(false, ToolExitCodes.NoResult)]
    public async Task A_wsl_boot_apply_registers_the_task_only_in_an_elevated_process(bool isElevated, int exitCode)
    {
        // Arrange
        using WorkstationHarness harness = new(""" "wslBoot": { "task": "example-boot" } """, static _ => new ProcessOutput(0, "Example\r\n"))
        {
            IsWindows = true,
            IsElevated = isElevated,
        };

        // Act
        var run = await harness.Run("wsl-boot", "apply", "--distribution", "example");

        // Assert
        run.ExitCode.ShouldBe(exitCode, run.Error);
        harness.ScheduledTask.Registrations.Count.ShouldBe(isElevated ? 1 : 0);
    }

    [Fact]
    public async Task A_firewall_plan_reports_the_missing_rule()
    {
        // Arrange
        using WorkstationHarness harness = new(Firewall, static run => run.FileName switch
        {
            var program when program.EndsWith("wsl.exe", StringComparison.Ordinal) => new ProcessOutput(0, "Example\r\n"),
            @"C:\Example\overlay.exe" => new ProcessOutput(0, "198.51.100.7\r\n"),
            _ => new ProcessOutput(0, "[]"),
        })
        {
            IsWindows = true,
        };

        // Act
        var run = await harness.Run("hyperv-firewall", "plan", "--distribution", "Example");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldBe("hyperv-firewall: would create the rule example-web for TCP 8443 at 198.51.100.7 from 198.51.100.0/24\n");
    }

    [Theory]
    [InlineData("hyperv-firewall plan")]
    [InlineData("hyperv-firewall plan --distribution=")]
    public async Task A_firewall_command_without_a_distribution_does_not_run(string commandLine)
    {
        // Arrange
        using WorkstationHarness harness = new(Firewall) { IsWindows = true };

        // Act
        var run = await harness.Run(ToolReadme.Arguments(commandLine));

        // Assert
        run.ExitCode.ShouldNotBe(ToolExitCodes.Success);
        run.Error.ShouldContain("--distribution", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }
}
