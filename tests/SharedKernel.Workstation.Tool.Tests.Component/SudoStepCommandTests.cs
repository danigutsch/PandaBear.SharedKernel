using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests when the commands use <c>sudo</c> and that it forgets its credentials afterwards.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class SudoStepCommandTests
{
    private const string Ufw = """ "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """;
    private const string Networks = """ "libvirtNetworks": { "connection": "qemu:///system", "stopped": ["example-net"] } """;
    private const string Forget = "/usr/bin/sudo -k";

    private static readonly ProcessOutput Active = new(0, "Status: active\n8443/tcp ALLOW Anywhere\n");

    [LinuxTheory]
    [InlineData("ufw", ".config/sharedkernel-workstation.json")]
    [InlineData("ufw", ".config")]
    [InlineData("ufw", "")]
    [InlineData("lan-route", ".config")]
    [InlineData("libvirt-network", ".config")]
    [InlineData("ssh-listener", ".config")]
    [InlineData("wsl conf", ".config")]
    [InlineData("wsl journal", ".config")]
    [InlineData("system-files", ".config")]
    [InlineData("account", ".config")]
    [InlineData("systemd-dropins", ".config")]
    [InlineData("marker-files", ".config")]
    [InlineData("cpu-packages", ".config")]
    [InlineData("guest-vm", ".config")]
    [SupportedOSPlatform("linux")]
    public async Task A_configuration_that_another_account_can_change_never_reaches_sudo(string command, string path)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(Ufw + "," + Networks);
        File.SetUnixFileMode(Path.Join(harness.Root, path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var plan = await harness.Run([.. command.Split(' '), "plan", "--allow-elevation"]);
        var apply = await harness.Run([.. command.Split(' '), "apply", "--allow-elevation"]);

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        apply.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        plan.Error.ShouldStartWith(
            ".config/sharedkernel-workstation.json decides which programs run, what an elevated command does, or where a secret goes, so ", StringComparison.Ordinal);
        apply.Error.ShouldBe(plan.Error);
        harness.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("ufw")]
    [InlineData("libvirt-network")]
    public async Task An_apply_without_allow_elevation_runs_nothing(string command)
    {
        // Arrange
        using WorkstationHarness harness = new(Ufw + "," + Networks);

        // Act
        var run = await harness.Run(command, "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"{command} changes the host as root. Add --allow-elevation to allow sudo.");
        harness.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("wsl conf", "conf")]
    [InlineData("wsl journal", "journal")]
    [InlineData("account", "account")]
    [InlineData("ssh-listener", "ssh-listener")]
    [InlineData("guest-vm", "guest-vm")]
    public async Task An_apply_without_allow_elevation_names_the_command_before_a_missing_section(string command, string name)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(string.Empty);

        // Act
        var run = await harness.Run([.. command.Split(' '), "apply"]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldBe($"{name} changes the host as root. Add --allow-elevation to allow sudo.\n");
    }

    [Fact]
    public async Task A_ufw_plan_without_allow_elevation_stops_at_the_read_that_needs_root()
    {
        // Arrange
        using var harness = WorkstationHarness.WithUfw(static _ => Active);

        // Act
        var run = await harness.Run("ufw", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "ufw: only root can read the state of ufw. Add --allow-elevation to allow sudo.");
        harness.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_libvirt_plan_reads_as_the_account_without_sudo()
    {
        // Arrange
        using WorkstationHarness harness = new(Networks, static _ => new ProcessOutput(0, "\n"));
        harness.Write("usr/bin/virsh", string.Empty);

        // Act
        var run = await harness.Run("libvirt-network", "plan");

        // Assert
        run.ShouldSucceed();
        harness.Commands.ShouldBe(["/usr/bin/virsh --connect qemu:///system --readonly net-list --all --name"]);
    }

    [Fact]
    public async Task A_plan_never_asks_for_a_password_and_ends_with_sudo_forgetting_its_credentials()
    {
        // Arrange
        using var harness = WorkstationHarness.WithUfw(static _ => Active);

        // Act
        var run = await harness.Run("ufw", "plan", "--allow-elevation");

        // Assert
        run.ShouldSucceed();
        harness.Commands[0].ShouldStartWith("/usr/bin/sudo -n -- /usr/bin/env -i ", StringComparison.Ordinal);
        harness.Commands[^1].ShouldBe(Forget);
    }

    [Fact]
    public async Task An_apply_ends_with_sudo_forgetting_its_credentials()
    {
        // Arrange
        using var harness = WorkstationHarness.WithUfw(static _ => Active);

        // Act
        var run = await harness.Run("ufw", "apply", "--allow-elevation");

        // Assert
        run.ShouldSucceed();
        harness.Commands[0].ShouldStartWith("/usr/bin/sudo -- /usr/bin/env -i ", StringComparison.Ordinal);
        harness.Commands[^1].ShouldBe(Forget);
    }

    [Fact]
    public async Task A_canceled_apply_still_makes_sudo_forget_its_credentials()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using var harness = WorkstationHarness.WithUfw(run =>
        {
            if (run.Arguments.Contains("status"))
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }

            return new ProcessOutput(0, string.Empty);
        });
        Func<Task> apply = async () => await harness.Run(cancellation.Token, "ufw", "apply", "--allow-elevation");

        // Act
        await apply.ShouldThrow<OperationCanceledException>();

        // Assert
        harness.Commands[^1].ShouldBe(Forget);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Credentials_that_stay_cached_exit_2_with_what_to_do(string mode)
    {
        // Arrange
        using var harness = WorkstationHarness.WithUfw(static run => run.Arguments is ["-k"] ? new ProcessOutput(1, string.Empty, "sudo: broken") : Active);

        // Act
        var run = await harness.Run("ufw", mode, "--allow-elevation");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "sudo failed with exit code 1. sudo: broken The credentials of sudo can still be cached. Run sudo -k.");
    }

    [Fact]
    public async Task A_host_without_libvirt_needs_no_sudo()
    {
        // Arrange
        using WorkstationHarness harness = new(Networks);

        // Act
        var run = await harness.Run("libvirt-network", "apply", "--allow-elevation");

        // Assert
        run.ShouldSucceed();
        harness.Commands.ShouldBeEmpty();
    }
}
