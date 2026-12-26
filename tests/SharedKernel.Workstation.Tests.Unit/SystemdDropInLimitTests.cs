using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the least and the largest limits of a drop-in file, and the units that need an acknowledgement.</summary>
[Trait(TestTraitNames.CapabilityName, "SystemdDropIns")]
[SupportedOSPlatform("linux")]
public sealed class SystemdDropInLimitTests
{
    [Theory]
    [InlineData("example.service", "Service", "MemoryMax", "1")]
    [InlineData("example.service", "Service", "MemoryMax", "16777215")]
    [InlineData("example.service", "Service", "MemoryMax", "16383K")]
    [InlineData("example.service", "Service", "MemoryMax", "15M")]
    [InlineData("example.service", "Service", "MemoryHigh", "1M")]
    [InlineData("example.service", "Service", "MemoryMax", "4%")]
    [InlineData("example.service", "Service", "TasksMax", "15")]
    [InlineData("example.service", "Service", "TasksMax", "4%")]
    [InlineData("example.service", "Service", "TasksMax", "1K")]
    [InlineData("example.service", "Service", "CPUQuota", "4%")]
    [InlineData("example.service", "Service", "LimitNOFILE", "255")]
    [InlineData("example.service", "Service", "LimitNOFILE", "255:4096")]
    [InlineData("example.service", "Service", "LimitNOFILE", "4096:1024")]
    [InlineData("example.service", "Service", "TimeoutStartSec", "1ms")]
    [InlineData("example.service", "Service", "TimeoutStartSec", "999ms")]
    [InlineData("example.service", "Service", "TimeoutStopSec", "0s")]
    [InlineData("example.service", "Service", "TimeoutStopSec", "30")]
    [InlineData("example.service", "Service", "RestartSec", "2d")]
    [InlineData("example.service", "Service", "RestartSec", "5")]
    [InlineData("example.service", "Service", "RestartSec", "infinity")]
    [InlineData("example.service", "Unit", "StartLimitIntervalSec", "25h")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "2d")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "86401s")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "infinity")]
    [InlineData("example.timer", "Timer", "AccuracySec", "1441min")]
    [InlineData("tmp.mount", "Mount", "TimeoutSec", "10ms")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=15M")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=1")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=4%")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,nr_inodes=1")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,nr_blocks=1")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=1G,size=2G")]
    public void A_limit_that_keeps_a_unit_from_working_is_refused(string unit, string section, string key, string value)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn(unit, "50-example.conf", section, key, value);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"files[0].settings.{section}.{key} has a value that is not accepted.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example.service", "Service", "MemoryMax", "16M")]
    [InlineData("example.service", "Service", "MemoryMax", "16777216")]
    [InlineData("example.service", "Service", "MemoryMax", "5%")]
    [InlineData("example.service", "Service", "MemoryMax", "1T")]
    [InlineData("example.service", "Service", "MemoryHigh", "infinity")]
    [InlineData("example.service", "Service", "MemorySwapMax", "0")]
    [InlineData("example.service", "Service", "MemorySwapMax", "1K")]
    [InlineData("example.service", "Service", "TasksMax", "16")]
    [InlineData("example.service", "Service", "TasksMax", "5%")]
    [InlineData("example.service", "Service", "TasksMax", "infinity")]
    [InlineData("example.service", "Service", "CPUQuota", "5%")]
    [InlineData("example.service", "Service", "LimitNOFILE", "256")]
    [InlineData("example.service", "Service", "LimitNOFILE", "256:infinity")]
    [InlineData("example.service", "Service", "LimitNOFILE", "infinity")]
    [InlineData("example.service", "Service", "TimeoutStartSec", "1000ms")]
    [InlineData("example.service", "Service", "TimeoutStartSec", "infinity")]
    [InlineData("example.service", "Service", "RestartSec", "100ms")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "1d")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "0s")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=16M")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,size=5%")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,nr_inodes=1k,nr_blocks=4k")]
    public void The_least_and_the_largest_limit_are_accepted(string unit, string section, string key, string value)
    {
        // Act
        var step = IdleStep.DropIn(unit, "50-example.conf", section, key, value);

        // Assert
        step.Name.ShouldBe("systemd-dropins");
    }

    [Theory]
    [InlineData("user.slice", "Slice")]
    [InlineData("system.slice", "Slice")]
    [InlineData("example.slice", "Slice")]
    [InlineData("ssh.service", "Service")]
    [InlineData("sshd.service", "Service")]
    [InlineData("sshd@example.service", "Service")]
    [InlineData("user@1000.service", "Service")]
    [InlineData("getty@tty1.service", "Service")]
    [InlineData("systemd-logind.service", "Service")]
    [InlineData("systemd-networkd.service", "Service")]
    [InlineData("dbus.service", "Service")]
    [InlineData("dbus-broker.service", "Service")]
    [InlineData("polkit.service", "Service")]
    [InlineData("NetworkManager.service", "Service")]
    [InlineData("gdm.service", "Service")]
    [InlineData("gdm3.service", "Service")]
    [InlineData("sddm.service", "Service")]
    [InlineData("lightdm.service", "Service")]
    [InlineData("ufw.service", "Service")]
    [InlineData("firewalld.service", "Service")]
    [InlineData("nftables.service", "Service")]
    [InlineData("iptables.service", "Service")]
    [InlineData("auditd.service", "Service")]
    [InlineData("apparmor.service", "Service")]
    [InlineData("fail2ban.service", "Service")]
    [InlineData("serial-getty@ttyS0.service", "Service")]
    [InlineData("console-getty.service", "Service")]
    [InlineData("container-getty@1.service", "Service")]
    [InlineData("user-runtime-dir@1000.service", "Service")]
    [InlineData("sssd.service", "Service")]
    [InlineData("ip6tables.service", "Service")]
    [InlineData("netfilter-persistent.service", "Service")]
    public void A_unit_for_the_login_or_the_protection_must_be_acknowledged(string unit, string section)
    {
        // Arrange
        SystemdDropInEntry entry = new(unit, "50-example.conf", IdleStep.Settings(section, "MemoryMax", "1G"));
        Action create = () => _ = IdleStep.Of(new SystemdDropInsDeclaration([entry]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();
        var acknowledged = IdleStep.Of(new SystemdDropInsDeclaration([entry], acknowledgedUnits: [unit]));

        // Assert
        exception.Message.ShouldStartWith(
            $"files[0].unit {unit} can lock you out or switch a protection off. Name it in acknowledgedUnits, too.", StringComparison.Ordinal);
        acknowledged.Name.ShouldBe("systemd-dropins");
    }

    [Fact]
    public void An_acknowledged_unit_without_a_file_is_refused()
    {
        // Arrange
        SystemdDropInEntry entry = new("a.service", "a.conf", IdleStep.Settings("Service", "MemoryMax", "1G"));
        Action create = () => _ = IdleStep.Of(new SystemdDropInsDeclaration([entry], acknowledgedUnits: ["ssh.service"]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("acknowledgedUnits[0] must be a unit that files names.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Another_name_of_a_unit_blocks_the_step()
    {
        // Arrange
        using DropInScenario host = new();
        host.Unit = new ProcessOutput(0, "Id=other.mount\nType=tmpfs\nLoadState=loaded\nNeedDaemonReload=no\n");

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("tmp.mount is another name of other.mount. Declare that one.");
        host.System.Commands.ShouldBeEmpty();
    }
}
