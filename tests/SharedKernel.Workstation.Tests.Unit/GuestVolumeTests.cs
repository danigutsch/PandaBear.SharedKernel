using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that the encrypted volume of a guest never costs data and that its key stays with root.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
[SupportedOSPlatform("linux")]
public sealed class GuestVolumeTests
{
    private const string Format = "cryptsetup luksFormat ";

    private static readonly string WithDevice = GuestSettings.With("storage", """{ "rootSize": "40GiB", "persistentMount": "/persist", "source": "/dev/vg0/ready" }""");

    [LinuxFact]
    public async Task A_volume_that_it_did_not_create_is_never_touched()
    {
        // Arrange
        using GuestScenario host = new() { Volumes = "  sandbox\n" };

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldStartWith("vg0/sandbox exists but /etc/crypttab does not name sandbox-vm, so this command did not finish it", StringComparison.Ordinal);
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_recorded_volume_that_is_missing_stops_the_run()
    {
        // Arrange
        using GuestScenario host = new();
        host.Write("etc/crypttab", "# names\nsandbox-vm UUID=x /key luks\n");

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldBe("/etc/crypttab names sandbox-vm, but vg0/sandbox does not exist. Check the entry, and remove it when it is stale.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("ext4\n", "volume-1", "regular file:0:400:64\n", "/dev/vg0/sandbox carries a signature (ext4), so it may hold data.")]
    [InlineData("", "", "regular file:0:400:64\n", "lvs printed no single identity for vg0/sandbox.")]
    [InlineData("", "volume-1", "regular file:1000:400:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "regular file:0:644:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "regular file:0:600:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "symbolic link:0:400:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "regular empty file:0:400:0\n", "/etc/sandbox-vm/luks.key must belong to root")]
    public async Task Nothing_is_formatted_unless_the_volume_is_new_and_blank_and_the_key_is_safe(string signature, string id, string key, string problem)
    {
        // Arrange
        using GuestScenario host = new() { Signature = signature, VolumeId = id, KeyStatus = key };

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("volume").ShouldContain(problem, StringComparison.Ordinal);
        host.Changes.ShouldNotContain(static line => line.StartsWith(Format, StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_volume_that_another_took_the_place_of_is_not_formatted()
    {
        // Arrange
        using GuestScenario host = new();
        host.Answers = line =>
        {
            // WHY: The signature is asked for only after the identity, so a change here comes between creation and format.
            if (line.StartsWith("mv ", StringComparison.Ordinal))
            {
                host.VolumeId = "volume-2";
            }

            return null;
        };

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("volume").ShouldContain("vg0/sandbox is not the volume that this run created, so it was not formatted.", StringComparison.Ordinal);
        host.Changes.ShouldNotContain(static line => line.StartsWith(Format, StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task The_key_of_the_volume_never_exists_outside_root()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        await host.Apply();

        // Assert
        string[] expected =
        [
            "install -D -m 0400 -- /dev/null /etc/sandbox-vm/luks.key.new",
            "dd if=/dev/urandom of=/etc/sandbox-vm/luks.key.new bs=64 count=1 iflag=fullblock conv=notrunc,fsync status=none",
            "mv --no-clobber --no-target-directory -- /etc/sandbox-vm/luks.key.new /etc/sandbox-vm/luks.key",
        ];
        host.Changes.Among(expected).ShouldBe(expected);
        host.Observer.Runs.ShouldNotContain(static run => run.Arguments.Any(static argument => argument.Contains("luks.key", StringComparison.Ordinal)));
    }

    [LinuxFact]
    public async Task A_present_key_is_kept()
    {
        // Arrange
        using GuestScenario host = new();
        host.Write("etc/sandbox-vm/luks.key", "an earlier key");

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes.ShouldNotContain(static line => line.StartsWith("dd ", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_locked_volume_is_only_unlocked()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Remove("dev/mapper/sandbox-vm");

        // Act
        var plan = await host.Plan();

        // Assert
        plan.Step("volume").Observed.Descriptions().ShouldBe(["unlock vg0/sandbox"]);
    }

    [LinuxFact]
    public async Task The_other_lines_of_the_table_are_kept()
    {
        // Arrange
        using GuestScenario host = new();
        host.Write("etc/crypttab", "data UUID=x /key luks");

        // Act
        await host.Apply();

        // Assert
        host.Read("etc/crypttab").ShouldBe(
            "data UUID=x /key luks\nsandbox-vm UUID=11111111-2222-3333-4444-555555555555 /etc/sandbox-vm/luks.key luks,nofail\n");
    }

    [LinuxFact]
    public async Task A_named_device_is_used_without_any_encryption()
    {
        // Arrange
        using GuestScenario host = new(WithDevice);
        host.Write("dev/vg0/ready", string.Empty);
        host.Remove("usr/sbin/cryptsetup");

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes[0].ShouldBe("incus storage create sandbox zfs source=/dev/vg0/ready");
    }

    [LinuxFact]
    public async Task A_named_device_that_holds_something_is_not_overwritten()
    {
        // Arrange
        using GuestScenario host = new(WithDevice) { Signature = "zfs_member\n" };
        host.Write("dev/vg0/ready", string.Empty);

        // Act
        await host.Apply();

        // Assert
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_named_device_that_is_missing_stops_the_run()
    {
        // Arrange
        using GuestScenario host = new(WithDevice);

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldBe("guestVm.storage.source names /dev/vg0/ready, which this host does not have.");
    }

    [LinuxFact]
    public async Task A_present_file_that_is_no_key_of_root_stops_the_run_before_the_volume_exists()
    {
        // Arrange
        using GuestScenario host = new() { KeyStatus = "regular file:0:644:64\n" };
        host.Write("etc/sandbox-vm/luks.key", "another file");

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldStartWith("/etc/sandbox-vm/luks.key must belong to root", StringComparison.Ordinal);
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_table_is_replaced_by_a_rename_and_keeps_its_permissions_and_a_backup()
    {
        // Arrange
        const string Present = "data UUID=x /key luks\n";
        using GuestScenario host = new();
        host.Write("etc/crypttab", Present);
        host.SetMode("etc/crypttab", HomeFileModes.OwnerOnly);

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Mode("etc/crypttab").ShouldBe(HomeFileModes.OwnerOnly);
        host.Read("etc/crypttab.before-workstation").ShouldBe(Present);
        host.Read("etc/crypttab.workstation-new").ShouldBeNull();
        host.Changes.ShouldNotContain(static line => line.StartsWith("install ", StringComparison.Ordinal) && line.EndsWith(" /etc/crypttab", StringComparison.Ordinal));
        string[] expected =
        [
            "sync -- /etc/crypttab.workstation-new",
            "mv --force --no-target-directory -- /etc/crypttab.workstation-new /etc/crypttab",
            "sync -- /etc",
        ];
        host.Changes.Among(expected).ShouldBe(expected);
        host.Leftovers.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_table_that_only_root_can_read_is_read_through_root()
    {
        // Arrange
        const string Present = "data UUID=x /key luks\n";
        using GuestScenario host = new();
        host.Write("etc/crypttab", Present);
        host.SetMode("etc/crypttab", UnixFileMode.None);

        // Act
        var apply = await host.Apply();
        var plan = await host.Plan();

        // Assert
        apply.IsComplete.ShouldBeTrue(apply.Problems());
        plan.PlannedCount.ShouldBe(0, plan.Problems());
        host.Mode("etc/crypttab").ShouldBe(UnixFileMode.None);
        host.SetMode("etc/crypttab", HomeFileModes.OwnerOnly);
        host.Read("etc/crypttab").ShouldBe(Present + "sandbox-vm UUID=11111111-2222-3333-4444-555555555555 /etc/sandbox-vm/luks.key luks,nofail\n");
    }

    [LinuxTheory]
    [InlineData((byte)0xFF)]
    [InlineData((byte)0xC3)]
    public async Task A_table_that_only_root_can_read_must_be_text(byte invalid)
    {
        // Arrange
        using GuestScenario host = new();
        host.Write("etc/crypttab", [invalid, (byte)' ', (byte)'x', (byte)'\n']);
        host.SetMode("etc/crypttab", UnixFileMode.None);

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldBe("/etc/crypttab is not UTF-8 text, so it is not used.");
    }

    [LinuxTheory]
    [InlineData("cryptsetup luksUUID ", "sandbox-vm UUID=x /key luks\n", "/etc/crypttab names sandbox-vm already, so nothing was added to it.")]
    [InlineData("sync -- /etc/crypttab.workstation-new", "data UUID=y /key luks\n", "/etc/crypttab changed while it was replaced, and was kept.")]
    public async Task A_table_that_changed_after_the_plan_is_kept(string moment, string content, string problem)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(moment);
        using GuestScenario host = new();
        host.Answers = line =>
        {
            if (line.StartsWith(moment, StringComparison.Ordinal))
            {
                host.Write("etc/crypttab", content);
            }

            return null;
        };

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("volume").ShouldContain(problem, StringComparison.Ordinal);
        host.Read("etc/crypttab").ShouldBe(content);
        host.Read("etc/crypttab.workstation-new").ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData("sandbox-vm UUID=99999999-2222-3333-4444-555555555555 /etc/sandbox-vm/luks.key luks,nofail\n")]
    [InlineData("sandbox-vm /dev/sdb /etc/sandbox-vm/luks.key luks\n")]
    [InlineData("sandbox-vm UUID=11111111-2222-3333-4444-555555555555 /k luks\nsandbox-vm UUID=11111111-2222-3333-4444-555555555555 /k luks\n")]
    public async Task A_line_of_the_same_name_for_another_disk_is_refused(string table)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Write("etc/crypttab", table);
        host.Remove("dev/mapper/sandbox-vm");
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("volume").ShouldStartWith("/etc/crypttab must name sandbox-vm once, with the UUID 11111111-2222-3333-4444-555555555555 of vg0/sandbox.", StringComparison.Ordinal);
        host.Changes.Length.ShouldBe(before);
    }

    [LinuxFact]
    public async Task An_unlocked_device_of_the_same_name_on_another_disk_is_refused()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Write("sys/dev/block/252:1/slaves/dm-0/dev", "8:16\n");

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("volume").ShouldBe("/dev/mapper/sandbox-vm is unlocked from another device than vg0/sandbox, so nothing on it is used.");
    }

    [LinuxTheory]
    [InlineData("character special file", null, null, "/dev/vg0/ready is not a block device.")]
    [InlineData("block special file", "sys/dev/block/252:0/holders/dm-7", null, "/dev/vg0/ready is used by dm-7, so nothing was written to it.")]
    [InlineData("block special file", null, "30 22 252:0 / /data rw - ext4 /dev/vg0/ready rw\n", "/dev/vg0/ready is mounted, so nothing was written to it.")]
    public async Task A_named_device_that_is_in_use_or_no_disk_stops_the_run(string type, string? holder, string? mounts, string problem)
    {
        // Arrange
        using GuestScenario host = new(WithDevice) { DeviceType = type };
        host.Write("dev/vg0/ready", string.Empty);
        if (holder is not null)
        {
            host.Write(holder, string.Empty);
        }

        if (mounts is not null)
        {
            host.Write("proc/self/mountinfo", mounts);
        }

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("storage").ShouldBe(problem);
        host.Changes.ShouldBeEmpty();
    }
}
