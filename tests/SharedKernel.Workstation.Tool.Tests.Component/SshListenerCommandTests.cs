namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests when the <c>ssh-listener</c> command uses <c>sudo</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class SshListenerCommandTests
{
    private const string Section = """ "sshListener": { "port": 2222, "account": "example", "hardening": "hardening.conf" } """;

    [LinuxFact]
    public async Task A_plan_reads_as_the_account_without_sudo()
    {
        // Arrange
        using WorkstationHarness harness = new(Section);
        Directory.CreateDirectory(Path.Join(harness.Root, "run/systemd/system"));
        harness.Write("hardening.conf", "AllowUsers {account}\n");

        // Act
        var run = await harness.Run("ssh-listener", "plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldStartWith("ssh-listener: would install /etc/ssh/sshd_config.d/10-hardening.conf (SHA-256 ", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_apply_installs_through_sudo_and_ends_with_sudo_forgetting_its_credentials()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, string.Empty));
        Directory.CreateDirectory(Path.Join(harness.Root, "run/systemd/system"));
        harness.Write("hardening.conf", "AllowUsers {account}\n");

        // Act
        _ = await harness.Run("ssh-listener", "apply", "--allow-elevation");

        // Assert
        harness.Commands[0].ShouldStartWith("/usr/bin/sudo -- /usr/bin/env -i ", StringComparison.Ordinal);
        harness.Commands[0].ShouldEndWith(" /etc/ssh/sshd_config.d/10-hardening.conf", StringComparison.Ordinal);
        harness.Commands[^1].ShouldBe("/usr/bin/sudo -k");
    }

    [Fact]
    public async Task An_apply_without_allow_elevation_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Section);

        // Act
        var run = await harness.Run("ssh-listener", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "ssh-listener changes the host as root. Add --allow-elevation to allow sudo.");
    }

    [Fact]
    public async Task Another_account_than_the_declared_one_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Section.Replace("\"example\"", "\"other\"", StringComparison.Ordinal));

        // Act
        var run = await harness.Run("ssh-listener", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "sshListener.account must be the account that runs the command.");
    }
}
