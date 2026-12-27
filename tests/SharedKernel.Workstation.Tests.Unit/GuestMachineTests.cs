using System.Runtime.Versioning;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how a run creates and starts the guest and records its host key, whatever the guest answers.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
[SupportedOSPlatform("linux")]
public sealed class GuestMachineTests
{
    private const string Record = "known_hosts";

    [LinuxFact]
    public async Task The_host_key_is_recorded_owner_only_and_the_change_needs_elevation()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        var report = await host.Apply();

        // Assert
        report.Step("host-key").Executions.ShouldHaveSingleItem().Privilege.ShouldBe(ChangePrivilege.Elevated);
        var file = Path.Join(host.Access, Record);
        var record = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        record.ShouldBe($"172.30.5.10 ssh-ed25519 {SshKeys.Ed25519(1)}\n");
        File.GetUnixFileMode(file).ShouldBe(HomeFileModes.OwnerOnly);
        File.GetUnixFileMode(host.Access).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [LinuxFact]
    public async Task A_new_host_key_of_the_guest_replaces_the_recorded_one_and_both_are_named()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.HostKey = $"ssh-ed25519 {SshKeys.Ed25519(2)}\n";

        // Act
        var plan = await host.Plan();
        var apply = await host.Apply();

        // Assert
        var change = plan.Step("host-key").Observed.Descriptions().ShouldHaveSingleItem();
        change.ShouldStartWith("replace the recorded SSH host key of the guest sandbox (SHA256:", StringComparison.Ordinal);
        change.Split("SHA256:").Length.ShouldBe(3);
        apply.IsComplete.ShouldBeTrue(apply.Problems());
        var record = await File.ReadAllTextAsync(Path.Join(host.Access, Record), TestContext.Current.CancellationToken);
        record.ShouldContain(SshKeys.Ed25519(2), StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task The_host_key_is_read_only_after_the_first_start_has_ended()
    {
        // Arrange
        using GuestScenario host = new();
        host.FirstBoot.Clear();
        host.FirstBoot.Enqueue(new ProcessOutput(1, string.Empty, "Error: the agent is not running"));
        host.FirstBoot.Enqueue(GuestScenario.Status("not started"));
        host.FirstBoot.Enqueue(GuestScenario.Status("running"));
        host.FirstBoot.Enqueue(GuestScenario.Status("done"));

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        var asked = host.Commands.Where(static line => line.StartsWith("timeout ", StringComparison.Ordinal)).ToArray();
        asked.Skip(1).TakeWhile(static line => line.EndsWith("cloud-init status", StringComparison.Ordinal)).Count().ShouldBe(4);
        asked[5].ShouldEndWith("ssh_host_ed25519_key.pub", StringComparison.Ordinal);
        asked[0].ShouldStartWith("timeout --signal=TERM --kill-after=2 15 /usr/bin/incus exec sandbox -- ", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("error - done", true)]
    [InlineData("error - running", false)]
    [InlineData("error - \u001b[2J", false)]
    [InlineData(null, false)]
    public async Task An_error_of_the_first_start_is_final_only_when_it_has_ended(string? extended, bool isComplete)
    {
        // Arrange
        using GuestScenario host = new() { Patience = Short };
        host.FirstBoot.Clear();
        host.FirstBoot.Enqueue(GuestScenario.Status("error", extended));

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBe(isComplete, report.Problems());
        report.Problems().ShouldNotContain('\u001b');
    }

    [LinuxFact]
    public async Task An_image_without_cloud_init_is_noted()
    {
        // Arrange
        using GuestScenario host = new();
        host.FirstBoot.Clear();
        host.FirstBoot.Enqueue(new ProcessOutput(127, string.Empty, "Error: Command not found"));

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Notes.ShouldContain("The image of the guest sandbox has no cloud-init, so nothing replaces its host key during the first start.");
    }

    [LinuxFact]
    public async Task A_guest_that_never_answers_holds_neither_a_plan_nor_an_apply()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Hangs = true;
        host.Patience = Short;

        // Act
        var plan = await host.Plan();
        var apply = await host.Apply();

        // Assert
        plan.Step("host-key").Observed.Descriptions().ShouldHaveSingleItem().ShouldEndWith("once the guest answers", StringComparison.Ordinal);
        apply.FailureOf("host-key").ShouldContain("did not finish its first start within", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_program_of_root_that_cannot_be_ended_counts_as_no_answer()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Answers = static line => line.StartsWith("timeout ", StringComparison.Ordinal) ? throw new AggregateException("Not every process could be ended.") : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.Step("host-key").Observed.Descriptions().ShouldHaveSingleItem().ShouldEndWith("once the guest answers", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(125, "timeout failed on this host")]
    [InlineData(126, "/usr/bin/incus cannot be run on this host")]
    public async Task A_command_that_the_host_cannot_run_in_the_guest_is_named_at_once(int exitCode, string problem)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Answers = line => line.StartsWith("timeout ", StringComparison.Ordinal) ? new ProcessOutput(exitCode, string.Empty) : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("host-key").ShouldContain(problem, StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("ssh-rsa AAAA")]
    [InlineData("ssh-ed25519 AAAA")]
    [InlineData("KEY\nother ssh-ed25519 KEY")]
    [InlineData("KEY \u001b[2J")]
    [InlineData("KEY comment more")]
    public async Task Anything_but_one_ed25519_key_is_never_recorded(string answer)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(answer);
        using GuestScenario host = new() { HostKey = answer.Replace("KEY", $"ssh-ed25519 {SshKeys.Ed25519(1)}", StringComparison.Ordinal) };

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("host-key").ShouldEndWith("The guest did not return one ed25519 host public key.", StringComparison.Ordinal);
        File.Exists(Path.Join(host.Access, Record)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_guest_without_protection_is_reported_as_incomplete()
    {
        // Arrange
        using GuestScenario host = new();
        host.Answers = static line => line == "incus start sandbox" ? new ProcessOutput(1, string.Empty, "Error: no memory") : null;
        await host.Apply();
        host.Answers = static _ => null;

        // Act
        var report = await host.Apply();

        // Assert
        host.Changes.ShouldNotContain(static line => line.EndsWith("security.protection.delete=true", StringComparison.Ordinal));
        report.BlockedReason("machine").ShouldStartWith("The guest sandbox is incomplete, because an earlier creation stopped part way.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_stopped_guest_is_started_by_an_apply()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["status"] = "Stopped";

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes[^1].ShouldBe("incus start sandbox");
    }

    [LinuxFact]
    public async Task An_image_with_another_fingerprint_never_starts()
    {
        // Arrange
        using GuestScenario host = new(GuestSettings.With("incus.fingerprint", $"\"{new string('b', 64)}\""));

        // Act
        var report = await host.Apply();

        // Assert
        host.Changes.ShouldContain($"incus init images:{new string('b', 64)} sandbox --vm --no-profiles --storage sandbox");
        report.FailureOf("machine").ShouldContain("and not the declared one, so the guest was not started.", StringComparison.Ordinal);
        host.Changes.ShouldNotContain("incus start sandbox");
    }

    [LinuxFact]
    public async Task An_answer_of_another_shape_is_not_taken_as_a_missing_guest()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"] = new JsonObject { ["error"] = "\u001b[2J" };

        // Act
        var report = await host.Apply();

        // Assert
        report.Problems().ShouldContain("'incus query /1.0/instances/sandbox' did not answer in the form of the REST API of Incus", StringComparison.Ordinal);
        report.Problems().ShouldNotContain('\u001b');
    }

    [LinuxFact]
    public async Task A_host_key_pair_that_lost_a_file_is_not_replaced()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        File.Delete(Path.Join(host.Access, "ssh_ed25519.pub"));

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("key").ShouldStartWith("~/.config/sandbox-vm must have both ssh_ed25519 and ssh_ed25519.pub", StringComparison.Ordinal);
    }

    private static GuestPatience Short => new(TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(5));

    [LinuxTheory]
    [InlineData("security.acls", null, "its network device has security.acls '' and not 'sandbox'")]
    [InlineData("security.acls.default.egress.action", "allow", "its network device has security.acls.default.egress.action 'allow' and not 'reject'")]
    [InlineData("security.acls.default.ingress.action", null, "its network device has security.acls.default.ingress.action '' and not 'reject'")]
    [InlineData("security.mac_filtering", "false", "its network device has security.mac_filtering 'false' and not 'true'")]
    [InlineData("network", "incusbr0", "its network device has network 'incusbr0' and not 'sandboxbr0'")]
    [InlineData("ipv4.routes", "0.0.0.0/0", "its network device has ipv4.routes '0.0.0.0/0' and not ''")]
    public async Task A_guest_whose_network_device_lost_its_isolation_is_not_taken_as_right(string key, string? value, string problem)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["devices"]!["eth0"]![key] = value;

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("machine").ShouldStartWith($"The guest sandbox is not isolated like a new one: {problem}.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("root", "source", "/", "its device root has source '/' and not ''")]
    [InlineData("root", "path", "/other", "its device root has path '/other' and not '/'")]
    [InlineData("persist", "source", "/home", "its device persist has source '/home' and not 'sandbox-persist'")]
    [InlineData("persist", "pool", null, "its device persist has pool '' and not 'sandbox'")]
    [InlineData("cloud-init", "source", "/etc", "its device cloud-init has source '/etc' and not 'cloud-init:config'")]
    [InlineData("cloud-init", "type", "unix-block", "its device cloud-init has type 'unix-block' and not 'disk'")]
    public async Task A_disk_of_a_guest_that_leads_to_the_host_is_not_taken_as_right(string device, string key, string? value, string problem)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(key);
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["devices"]![device]![key] = value;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("machine").ShouldStartWith($"The guest sandbox is not isolated like a new one: {problem}.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("raw.qemu")]
    [InlineData("raw.qemu.conf")]
    [InlineData("raw.qemu.scriptlet")]
    [InlineData("raw.apparmor")]
    public async Task A_guest_with_settings_past_the_provider_is_not_taken_as_right(string key)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["config"]![key] = "-device example";

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("machine").ShouldStartWith($"The guest sandbox is not isolated like a new one: it has the setting {key}.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("nic")]
    [InlineData("proxy")]
    [InlineData("disk")]
    [InlineData("unix-char")]
    [InlineData("unix-block")]
    [InlineData("unix-hotplug")]
    [InlineData("usb")]
    [InlineData("pci")]
    [InlineData("gpu")]
    public async Task A_guest_with_a_further_way_out_is_not_taken_as_right(string type)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["devices"]!["eth1"] = new JsonObject { ["type"] = type };
        host.Objects["/1.0/instances/sandbox"]["status"] = "Stopped";

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("machine").ShouldStartWith(
            $"The guest sandbox is not isolated like a new one: it has the further device eth1 of the type {type}.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_guest_with_a_profile_is_not_taken_as_right()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["profiles"] = new JsonArray("default");

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("machine").ShouldStartWith("The guest sandbox is not isolated like a new one: it uses the profile default.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_answer_of_the_guest_above_the_limit_counts_as_no_answer()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.HostKey += new string('\n', 1024 * 1024);

        // Act
        var report = await host.Plan();

        // Assert
        report.Step("host-key").Observed.Descriptions().ShouldHaveSingleItem().ShouldEndWith("once the guest answers", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_answer_of_the_provider_above_the_limit_stops_the_run()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Answers = static line => line == "incus query /1.0/storage-pools" ? new ProcessOutput(0, "[]" + new string(' ', 1024 * 1024)) : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("storage").ShouldBe("/usr/bin/incus gave no answer that can be used: more than 1 MiB.");
    }

    [LinuxFact]
    public async Task An_answer_that_the_runner_cut_off_stops_the_run_as_no_answer()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Answers = static line => line == "incus query /1.0/storage-pools"
            ? throw new ProcessLimitException("The process wrote more output than the limit allows.")
            : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("storage").ShouldStartWith("/usr/bin/incus gave no answer that can be used within ", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_provider_that_cannot_start_is_reported_as_that_and_not_as_no_answer()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Answers = static line => line == "incus query /1.0/storage-pools" ? throw new ProcessStartException("Failed to start /usr/bin/incus.") : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("storage").ShouldBe("Failed to start /usr/bin/incus.");
    }

    [LinuxFact]
    public async Task A_replaced_host_key_is_named_also_when_the_plan_could_not_see_it()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.HostKey = $"ssh-ed25519 {SshKeys.Ed25519(2)}\n";
        var asked = 0;
        host.Answers = line => line.StartsWith("timeout ", StringComparison.Ordinal) && asked++ == 0 ? new ProcessOutput(124, string.Empty) : null;

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        var note = host.Notes.First(static text => text.Contains("replaced", StringComparison.Ordinal));
        note.ShouldStartWith("The recorded SSH host key of the guest sandbox (SHA256:", StringComparison.Ordinal);
        note.Split("SHA256:").Length.ShouldBe(3);
    }

    [LinuxFact]
    public async Task An_image_without_a_declared_fingerprint_is_noted_while_the_guest_is_new()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        await host.Plan();
        var planned = host.Notes;
        await host.Apply();
        var applied = host.Notes;
        await host.Apply();

        // Assert
        const string Note = "guestVm.incus.fingerprint is not declared, so the server of images:debian/13/cloud decides which image the guest gets. Declare the SHA-256 of an image to pin it.";
        planned.ShouldContain(Note);
        applied.ShouldContain(Note);
        host.Notes.ShouldNotContain(Note);
    }
}
