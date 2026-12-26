namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the commands for dconf, the account, drop-in files, marker files, the packages of the processor, and the machine of Podman.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class HostCommandTests
{
    [LinuxTheory]
    [InlineData("account plan", "account: would add example to the group render\n")]
    [InlineData("systemd-dropins plan", "systemd-dropins: would install /etc/systemd/system/example.service.d/50-example.conf (SHA-256 ")]
    [InlineData("marker-files plan", "marker-files: would create the empty file /etc/containers/nodocker\n")]
    [InlineData("cpu-packages plan", "cpu-packages: would install the package example-microcode for the processor of ExampleVendor\n")]
    [InlineData("dconf plan", "dconf: would set the dconf key /org/example/theme to 'dark' (now unset)\n")]
    [InlineData("podman machine plan", "podman-machine: would create and start the default virtual machine of Podman, whose image is downloaded\n")]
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
    [InlineData("cpu-packages", "install -- example-microcode")]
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

    [LinuxTheory]
    [InlineData("dconf")]
    [InlineData("podman machine")]
    public async Task Root_never_changes_what_belongs_to_the_account(string command)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var harness = HostSections.Create();
        harness.IsElevated = true;

        // Act
        var run = await harness.Run([.. command.Split(' '), "apply"]);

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
    [InlineData("podman machine", "podmanMachine")]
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
