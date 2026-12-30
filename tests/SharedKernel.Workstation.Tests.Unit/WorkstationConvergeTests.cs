using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests in which order <see cref="WorkstationConverge"/> runs the declared sections, and what one of them holds back.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class WorkstationConvergeTests
{
    private static readonly string[] LinuxOrder =
    [
        "home-files", "wsl-conf", "wsl-journal", "account", "system-files", "systemd-dropins", "marker-files", "cpu-packages",
        "ufw", "lan-route", "ssh-listener", "libvirt-network", "dconf", "units", "engine-server", "engine-client", "engine-local",
    ];

    private static readonly string[] WindowsOrder = ["home-files", "engine-pipe", "engine-client", "power", "hyperv-firewall", "loopback-order", "dynamic-ports", "tailscale", "fonts", "wsl-boot"];

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sections_run_in_the_documented_order(bool isWindows)
    {
        // Arrange
        using var host = new ConvergeScenario(EverySection).OnWsl();
        host.IsWindows = isWindows;
        host.Distribution = "Example";

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.Select(static step => step.Name).ShouldBe(isWindows ? WindowsOrder : LinuxOrder);
    }

    [LinuxFact]
    public async Task An_apply_changes_the_host_in_order_and_ends_clean()
    {
        // Arrange
        using ConvergeScenario host = new(UserUnits, Dconf, Ufw, Account, HomeFiles);

        // Act
        var apply = await host.Apply();
        var plan = await host.Plan();

        // Assert
        host.Changes.ShouldBe(["usermod", "ufw", "dconf", "systemctl"]);
        Outcomes(apply).ShouldBe(["home-files: Applied", "account: Applied", "ufw: Applied", "dconf: Applied", "units: Applied"]);
        apply.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        apply.CredentialFailure.ShouldBeNull();
        plan.Run.IsComplete.ShouldBeTrue();
        plan.Verification.ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_configuration_that_another_account_can_change_never_reaches_a_step()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account);
        File.SetUnixFileMode(Path.Join(host.Root, WorkstationConfiguration.RelativePath), HomeFileModes.OwnerOnly | UnixFileMode.OtherWrite);

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldStartWith(
            ".config/sharedkernel-workstation.json decides which programs run", StringComparison.Ordinal);
        host.Commands.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_root_that_leads_through_a_link_is_refused()
    {
        // Arrange
        using TemporaryDirectory other = new();
        using ConvergeScenario host = new(HomeFiles);
        var link = Path.Join(other.Path, "link");
        Directory.CreateSymbolicLink(link, host.Root);
        host.Link = link;

        // Act
        var exception = await Record.ExceptionAsync(host.Apply);

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe(
            "The path of the root leads through a symbolic link. Resolve it once, and pass the result to every read.");
        host.HomeFile.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task A_section_that_is_not_declared_does_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Applied"]);
        report.Notes.ShouldBeEmpty();
        host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_plan_changes_nothing()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Account, Ufw, Dconf, UserUnits);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Changes", "account: Changes", "ufw: Changes", "dconf: Changes", "units: Changes"]);
        host.Changes.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
        host.Commands.Where(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal) && command != "/usr/bin/sudo -k")
            .ShouldAllSatisfy(static command => command.ShouldStartWith("/usr/bin/sudo -n -- ", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_failed_section_blocks_its_dependants_and_nothing_else()
    {
        // Arrange
        using var host = new ConvergeScenario(HomeFiles, Account, Ufw, Dconf, UserUnits, Wsl, Listener).OnWsl();
        File.Delete(Path.Join(host.Root, "tool.conf"));
        host.Fails = static program => program == "usermod";
        host.Write("etc/wsl.conf", "[boot]\n");

        // Act
        var report = await host.Apply();

        // Assert
        host.Changes.ShouldBe(["ufw", "dconf"]);
        Outcomes(report).ShouldBe(
            ["home-files: Blocked", "wsl-conf: Blocked", "account: Failed", "ufw: Applied", "ssh-listener: Blocked", "dconf: Applied", "units: Blocked"]);
        report.Run.Steps[4].Observed.Reason.ShouldBe("Requires 'wsl-conf', which did not end satisfied.");
        report.Run.Steps[6].Observed.Reason.ShouldBe("Requires 'home-files', which did not end satisfied.");
    }

    [LinuxFact]
    public async Task A_blocked_journal_does_not_hold_back_the_listener()
    {
        // Arrange
        using var host = new ConvergeScenario(Listener, """ "wsl": { "journal": { "SystemMaxUse": "1G" } } """).OnWsl();
        host.Write("hardening.conf", "AllowUsers {account}\n");
        host.Write("run/systemd/system/example", string.Empty);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["wsl-journal: Blocked", "ssh-listener: Changes"]);
    }

    [LinuxFact]
    public async Task Wsl_sections_on_a_physical_host_are_named_and_hold_back_nothing()
    {
        // Arrange
        using ConvergeScenario host = new(Listener, """ "wsl": { "conf": { "boot": { "systemd": "true" } }, "journal": { "SystemMaxUse": "1G" } } """);
        host.Write("hardening.conf", "AllowUsers {account}\n");
        host.Write("run/systemd/system/example", string.Empty);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["ssh-listener: Changes"]);
        report.Notes.ShouldBe(
        [
            "wsl-conf: not run by converge, because it needs a WSL distribution",
            "wsl-journal: not run by converge, because it needs a WSL distribution",
        ]);
    }

    [LinuxFact]
    public async Task A_section_for_another_system_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Power);

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["home-files: Applied"]);
        report.Notes.ShouldBe(["power: not run by converge, because it needs Windows"]);
    }

    [LinuxFact]
    public async Task The_section_for_another_computer_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(""" "remote": { "host": "example-box", "directory": "machine" } """);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBeEmpty();
        report.Notes.ShouldBe(["remote: not run by converge, because it needs its own command, workstation remote, on another computer"]);
    }

    [LinuxFact]
    public async Task A_document_section_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new(
            """ "privateFiles": { "receipt": ".local/state/receipt.json", "files": [{ "target": "token", "format": "raw", "member": "token" }] } """,
            """ "gitCredentials": { "receipt": ".local/state/credentials.json", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "token" }] } """,
            """ "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" } """,
            """ "authorizedKeys": { "marker": "# Example v1", "recovery": ".example-recovery" } """);

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldBeEmpty();
        report.Notes.ShouldBe(
        [
            "private-files: not run by converge, because it needs a decrypted document",
            "git-credentials: not run by converge, because it needs a decrypted document",
            "ssh-client: not run by converge, because it needs a decrypted document",
            "authorized-keys: not run by converge, because it needs a decrypted document",
        ]);
    }

    [LinuxFact]
    public async Task The_prefix_that_private_files_delivers_is_used_in_the_same_apply()
    {
        // Arrange
        FakeDocuments documents = new() { PrivateFiles = $$"""{ "token": "{{LanRouteHost.Prefix}}" }""" };
        using var host = documents.Host(PrivateFiles, LanRouteHost.Section.Replace("lan/prefix", "new/token", StringComparison.Ordinal));
        host.Write("usr/sbin/ip", string.Empty);
        host.Write("usr/bin/nmcli", string.Empty);
        host.Lan = new LanRouteHost();

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["private-files: Applied", "lan-route: Applied"]);
        report.Verification.ShouldNotBeNull().IsComplete.ShouldBeTrue();
        host.Lan.Changes.ShouldBe(["modify", "reapply"]);
    }

    [LinuxFact]
    public async Task A_note_of_the_local_network_is_in_the_report()
    {
        // Arrange
        using ConvergeScenario host = new(LanRouteHost.Section);

        // Act
        var report = await host.Plan();

        // Assert
        Outcomes(report).ShouldBe(["lan-route: Satisfied"]);
        report.Notes.ShouldBe(["lan-route: note: lan/prefix does not exist, so this host has no local network to keep on its link."]);
    }

    [LinuxFact]
    public async Task A_change_undone_by_a_later_section_fails_the_verify_pass()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        host.Changing = _ => File.Delete(host.HomeFile);

        // Act
        var report = await host.Apply();

        // Assert
        report.Run.IsComplete.ShouldBeTrue();
        report.Verification.ShouldNotBeNull().Steps.Where(static step => step.Observed.Kind != ObservationKind.Satisfied)
            .Select(static step => step.Name).ShouldBe(["home-files"]);
    }

    [LinuxFact]
    public async Task An_apply_that_does_not_end_complete_has_no_verify_pass()
    {
        // Arrange
        using ConvergeScenario host = new(Account, Dconf) { Fails = static program => program == "usermod" };

        // Act
        var report = await host.Apply();

        // Assert
        Outcomes(report).ShouldBe(["account: Failed", "dconf: Applied"]);
        report.Verification.ShouldBeNull();
    }

    [LinuxFact]
    public async Task Hyperv_rules_without_a_distribution_are_blocked()
    {
        // Arrange
        using ConvergeScenario host = new(Firewall) { IsWindows = true };

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldHaveSingleItem().Observed.Reason.ShouldBe("This section is for one WSL distribution. Name it with --distribution.");
        host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_guest_is_named_and_not_run()
    {
        // Arrange
        using ConvergeScenario host = new($""" "guestVm": {GuestSettings.With(string.Empty, null)} """);

        // Act
        var report = await host.Plan();

        // Assert
        report.Run.Steps.ShouldBeEmpty();
        report.Notes.ShouldBe(["guest-vm: not run by converge, because it needs its own command, workstation guest-vm apply"]);
    }
}
