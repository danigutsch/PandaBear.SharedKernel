using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the commands for dconf, the account, drop-in files, marker files, and the packages of the processor.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class HostCommandTests
{
    [LinuxTheory]
    [InlineData("account plan", "account: would add example to the group render\n")]
    [InlineData("systemd-dropins plan", "systemd-dropins: would install /etc/systemd/system/example.service.d/50-example.conf (SHA-256 ")]
    [InlineData("marker-files plan", "marker-files: would create the empty file /etc/containers/nodocker\n")]
    [InlineData("cpu-packages plan", "cpu-packages: would install the package intel-microcode for the processor of GenuineIntel\n")]
    [InlineData("dconf plan", "dconf: would set the dconf key /org/example/theme to 'dark' (now unset)\n")]
    public async Task A_plan_reads_without_sudo_and_exits_1_for_a_difference(string command, string output)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var harness = HostSections.Create();

        // Act
        var run = await harness.Run(command.Split(' '));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldStartWith(output, StringComparison.Ordinal);
        harness.Commands.ShouldNotContain(static program => program.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData("account", "/usr/sbin/usermod -aG render example")]
    [InlineData("systemd-dropins", "/usr/bin/systemctl daemon-reload")]
    [InlineData("marker-files", "/etc/containers/nodocker")]
    [InlineData("cpu-packages", "install -- intel-microcode")]
    public async Task An_apply_goes_through_sudo_with_an_empty_environment_and_ends_with_sudo_k(string command, string last)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var harness = HostSections.Create();

        // Act
        var refused = await harness.Run(command, "apply");
        var before = harness.Commands.Length;
        _ = await harness.Run(command, "apply", "--allow-elevation");

        // Assert
        refused.ShouldFail(ToolExitCodes.NoResult, $"{command} changes the host as root. Add --allow-elevation to allow sudo.");
        before.ShouldBe(0);
        var privileged = harness.Commands.Where(static program => program.StartsWith("/usr/bin/sudo", StringComparison.Ordinal)).ToArray();
        privileged[0].ShouldStartWith("/usr/bin/sudo -- /usr/bin/env -i ", StringComparison.Ordinal);
        privileged.ShouldContain(program => program.EndsWith(last, StringComparison.Ordinal));
        privileged[^1].ShouldBe("/usr/bin/sudo -k");
    }

    [LinuxFact]
    public async Task Apt_gets_its_variable_from_the_only_env_of_the_elevated_command()
    {
        // Arrange
        using var harness = HostSections.Create();

        // Act
        _ = await harness.Run("cpu-packages", "apply", "--allow-elevation");

        // Assert
        harness.Commands.ShouldContain(
            "/usr/bin/sudo -- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive "
            + "/usr/bin/apt-get --assume-yes --no-install-recommends --no-remove install -- intel-microcode");
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_dconf_configuration_that_another_account_can_change_starts_no_program()
    {
        // Arrange
        using var harness = HostSections.Create();
        File.SetUnixFileMode(Path.Join(harness.Root, ".config"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var plan = await harness.Run("dconf", "plan");
        var apply = await harness.Run("dconf", "apply");

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        plan.Error.ShouldContain(".config must belong to the running account or root", StringComparison.Ordinal);
        apply.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        apply.Error.ShouldBe(plan.Error);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Root_never_changes_what_belongs_to_the_account()
    {
        // Arrange
        using var harness = HostSections.Create();
        harness.IsElevated = true;

        // Act
        var run = await harness.Run("dconf", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command changes what belongs to your account. Run it without administrator rights.");
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("account", "account")]
    [InlineData("systemd-dropins", "systemdDropIns")]
    [InlineData("cpu-packages", "cpuPackages")]
    [InlineData("marker-files", "markerFiles")]
    [InlineData("dconf", "dconf")]
    public async Task A_missing_section_exits_2(string command, string section)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(string.Empty);

        // Act
        var run = await harness.Run([.. command.Split(' '), "plan"]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $".config/sharedkernel-workstation.json has no {section} section, which this command needs.");
    }

    [LinuxTheory]
    [InlineData("dconf")]
    [InlineData("account")]
    public async Task A_command_for_another_system_exits_2(string command)
    {
        // Arrange
        using var harness = HostSections.Create();
        harness.IsWindows = true;

        // Act
        var run = await harness.Run(command, "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Linux.");
    }
}
