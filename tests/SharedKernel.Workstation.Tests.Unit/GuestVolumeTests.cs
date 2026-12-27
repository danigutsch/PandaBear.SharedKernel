using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that the encrypted volume of a guest never costs data and that its key stays with root.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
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
    [InlineData("ext4\n", "volume-1", "0:400:64\n", "/dev/vg0/sandbox carries a signature (ext4), so it may hold data.")]
    [InlineData("", "", "0:400:64\n", "lvs printed no single identity for vg0/sandbox.")]
    [InlineData("", "volume-1", "1000:400:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "0:644:64\n", "/etc/sandbox-vm/luks.key must belong to root")]
    [InlineData("", "volume-1", "0:400:0\n", "/etc/sandbox-vm/luks.key must belong to root")]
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
}
