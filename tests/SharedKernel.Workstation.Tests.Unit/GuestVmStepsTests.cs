using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests a whole run of <see cref="GuestVmSteps"/>: what it changes, in which order, and what stops it.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
[SupportedOSPlatform("linux")]
public sealed class GuestVmStepsTests
{
    [LinuxFact]
    public async Task Apply_creates_the_guest_in_order_and_derives_every_address_from_the_bridge()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        string[] expected =
        [
            "lvcreate --wipesignatures n -L 100GiB -n sandbox vg0",
            "cryptsetup luksFormat --batch-mode --type luks2 --key-file /etc/sandbox-vm/luks.key /dev/vg0/sandbox",
            "cryptsetup open --key-file /etc/sandbox-vm/luks.key /dev/vg0/sandbox sandbox-vm",
            "incus storage create sandbox zfs source=/dev/mapper/sandbox-vm",
            "incus storage volume create sandbox sandbox-persist",
            "incus network create sandboxbr0 ipv4.address=172.30.5.1/24 ipv4.nat=false ipv4.routing=false ipv6.address=none dns.mode=none raw.dnsmasq=port=0",
            "ufw prepend deny in on sandboxbr0",
            "ufw prepend allow in on sandboxbr0 to any port 3128 proto tcp",
            "ufw prepend allow in on sandboxbr0 to any port 67 proto udp",
            "incus network acl create sandbox",
            "systemctl restart guest-sandbox-proxy.service",
            "incus init images:debian/13/cloud sandbox --vm --no-profiles --storage sandbox",
            "incus start sandbox",
            "incus config set sandbox security.protection.delete=true",
        ];
        host.Changes.Among(expected).ShouldBe(expected);
        host.Command("incus config device add sandbox eth0").Arguments.ShouldBe(
        [
            "config", "device", "add", "sandbox", "eth0", "nic", "network=sandboxbr0", "name=eth0", "ipv4.address=172.30.5.10",
            "security.mac_filtering=true", "security.ipv4_filtering=true", "security.ipv6_filtering=true", "security.acls=sandbox",
            "security.acls.default.egress.action=reject", "security.acls.default.ingress.action=reject",
        ]);
        host.Read("etc/squid/guest-sandbox.conf").ShouldNotBeNull().ShouldContain("http_port 172.30.5.1:3128\n", StringComparison.Ordinal);
        host.Read("etc/crypttab").ShouldBe("sandbox-vm UUID=11111111-2222-3333-4444-555555555555 /etc/sandbox-vm/luks.key luks,nofail\n");
    }

    [LinuxFact]
    public async Task The_cloud_init_data_gets_every_variable_and_the_included_file()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        await host.Apply();

        // Assert
        host.CloudInit.ShouldBe(
            $"""
            #cloud-config
            users: [worker]
            key: ssh-ed25519 {SshKeys.Ed25519(9)}
            proxy: http://172.30.5.1:3128
            domains: ["packages.example.org","*.cdn.example.org","registry.example.org"]
            mount: /persist
            vendor: |
              first line

              last line

            """);
        string.Join('\n', host.Commands).ShouldNotContain("#cloud-config", StringComparison.Ordinal);
        host.Command("sh ").Arguments[1].ShouldBe("exec /usr/bin/incus config set \"$1\" cloud-init.user-data - < \"$2\"");
        host.Command("sh ").Arguments[3].ShouldBe("sandbox");
        host.CloudInitMode.ShouldBe(HomeFileModes.OwnerOnly);
        host.Leftovers.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_converged_host_has_nothing_left_to_do()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.PlannedCount.ShouldBe(0, report.Problems());
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes.Length.ShouldBe(before);
    }

    [LinuxFact]
    public async Task A_plan_of_a_fresh_host_names_every_change_and_makes_none()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        var report = await host.Plan();

        // Assert
        report.IsBlocked.ShouldBeFalse(report.Problems());
        report.Steps.Where(static step => step.Observed.PlannedChanges.Count > 0).Select(static step => step.Name)
            .ShouldBe(["volume", "storage", "bridge", "firewall", "access", "proxy", "key", "machine", "host-key"]);
        host.Changes.ShouldBeEmpty();
        Directory.Exists(host.Access).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Routes_that_cannot_be_listed_stop_the_run_before_any_change()
    {
        // Arrange
        using GuestScenario host = new() { Routes = null };

        // Act
        var report = await host.Apply();

        // Assert
        report.Steps.First(static step => step.Observed.Kind == ObservationKind.Blocked).Observed.Reason
            .ShouldBe("The list of the routes failed with exit code 2. Cannot open netlink socket");
        host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_source_that_another_account_can_change_stops_the_run_before_any_program()
    {
        // Arrange
        using GuestScenario host = new();
        host.OpenSource("files/cloud-init.yaml");

        // Act
        var report = await host.Apply();

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        host.Commands.ShouldBeEmpty();
        host.Observer.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("usr/sbin/cryptsetup", "volume")]
    [InlineData("usr/bin/incus", "storage")]
    [InlineData("usr/sbin/ufw", "firewall")]
    [InlineData("usr/sbin/squid", "proxy")]
    [InlineData("usr/bin/ssh-keygen", "key")]
    public async Task A_step_without_its_program_says_what_to_install(string program, string step)
    {
        // Arrange
        using GuestScenario host = new();
        host.Remove(program);

        // Act
        var report = await host.Apply();

        // Assert
        var blocked = report.Steps.First(static candidate => candidate.Observed.Kind == ObservationKind.Blocked);
        blocked.Name.ShouldBe(step);
        blocked.Observed.Reason.ShouldBe($"Install /{program} first. The syspackages tool can install the package that has it.");
    }

    [LinuxFact]
    public async Task A_bridge_that_has_an_address_keeps_it()
    {
        // Arrange
        using GuestScenario host = new(GuestSettings.With("network.address", null));
        await host.Apply();
        host.Objects["/1.0/networks/sandboxbr0"]["config"]!["ipv4.address"]!.GetValue<string>().ShouldBe("10.20.30.1/24");
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes.Length.ShouldBe(before);
        host.Read("etc/squid/guest-sandbox.conf").ShouldNotBeNull().ShouldContain("acl guest src 10.20.30.10\n", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_bridge_with_another_address_than_the_declared_one_stops_the_run()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/networks/sandboxbr0"]["config"]!["ipv4.address"] = "172.30.6.1/24";

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("access").ShouldBe(
            "The bridge sandboxbr0 has the address 172.30.6.1/24, not the declared 172.30.5.1/24. Remove guestVm.network.address to keep the bridge, or remove the guest and the bridge.");
    }

    [LinuxFact]
    public async Task A_declared_range_that_a_route_uses_creates_no_bridge()
    {
        // Arrange
        using GuestScenario host = new() { Routes = """[{ "dst": "172.30.0.0/16", "dev": "vpn0" }]""" };

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("bridge").ShouldStartWith(
            "guestVm.network.address 172.30.5.1/24 is not free, because the route 172.30.0.0/16 on vpn0 overlaps its range.", StringComparison.Ordinal);
        host.Changes.ShouldNotContain(static line => line.StartsWith("incus network ", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_bridge_that_the_provider_cannot_place_is_not_attempted()
    {
        // Arrange
        using GuestScenario host = new(GuestSettings.With("network.address", null)) { Routes = """[{ "dst": "10.0.0.0/8", "dev": "vpn0" }]""" };

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("bridge").ShouldStartWith(
            "Incus cannot choose a range for the bridge sandboxbr0, because the route 10.0.0.0/8 on vpn0 contains every range", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_bridge_that_the_provider_could_not_place_is_explained()
    {
        // Arrange
        using GuestScenario host = new(GuestSettings.With("network.address", null));
        host.Answers = static line => line.StartsWith("incus network create ", StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "Error: Failed to automatically find an unused IPv4 subnet, manual configuration required")
            : null;

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("bridge").ShouldContain("because a route that Incus reads contains every range that it chooses from", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_route_inside_the_range_of_a_present_bridge_stops_the_run_before_root_is_asked()
    {
        // Arrange
        using GuestScenario host = new() { Routes = """[{ "dst": "172.30.5.0/24", "dev": "sandboxbr0" }, { "dst": "172.30.5.0/25", "dev": "vpn0" }]""" };

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("range").ShouldStartWith(
            "The route 172.30.5.0/25 on vpn0 takes traffic of the range 172.30.5.0/24 of the bridge sandboxbr0.", StringComparison.Ordinal);
        host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_wider_route_over_the_bridge_is_only_a_note()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Routes = """[{ "dst": "172.30.5.0/24", "dev": "sandboxbr0" }, { "dst": "172.16.0.0/12", "dev": "vpn0" }]""";

        // Act
        var report = await host.Plan();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Notes.ShouldHaveSingleItem().ShouldStartWith("The route 172.16.0.0/12 on vpn0 contains the range", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_guest_that_holds_another_address_stops_the_run()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/instances/sandbox"]["devices"]!["eth0"]!["ipv4.address"] = "172.30.9.10";
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("access").ShouldStartWith(
            "The guest sandbox has the address 172.30.9.10, but the bridge sandboxbr0 (172.30.5.0/24) gives it 172.30.5.10. Create the guest again: Run 'sudo incus config set sandbox security.protection.delete=false'",
            StringComparison.Ordinal);
        host.Changes.Length.ShouldBe(before);
    }

    [LinuxFact]
    public async Task The_network_rules_are_replaced_unless_they_are_exactly_the_two_derived_ones()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/network-acls/sandbox"]["egress"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["action"] = "allow", ["destination"] = "0.0.0.0/0\u001b[2J" });

        // Act
        var plan = await host.Plan();
        var apply = await host.Apply();

        // Assert
        plan.Step("access").Observed.Descriptions().ShouldBe(
            ["let the network ACL sandbox allow only the proxy at 172.30.5.1:3128 out and SSH from 172.30.5.1 in, and remove egress action=allow destination=0.0.0.0/0\\u001B[2J"]);
        apply.IsComplete.ShouldBeTrue(apply.Problems());
        host.Objects["/1.0/network-acls/sandbox"]["egress"]!.AsArray().Count.ShouldBe(1);
    }

    [LinuxFact]
    public async Task The_default_proxy_service_is_disabled_before_the_dedicated_one_starts()
    {
        // Arrange
        using GuestScenario host = new();
        host.Units.Add("squid.service");

        // Act
        await host.Apply();

        // Assert
        string[] expected =
        [
            "systemctl disable --now squid.service",
            "systemctl enable guest-sandbox-proxy.service",
            "systemctl restart guest-sandbox-proxy.service",
        ];
        host.Changes.Among(expected).ShouldBe(expected);
        host.Units.ShouldBe(["guest-sandbox-proxy.service"]);
    }

    [LinuxTheory]
    [InlineData("172.30.5.1:3128", "172.30.5.1:3128")]
    [InlineData("0.0.0.0:3128", "0.0.0.0:3128")]
    [InlineData("[::]:3128", "[::]:3128")]
    [InlineData("[::ffff:172.30.5.1]:3128", "172.30.5.1:3128")]
    public async Task Another_listener_at_the_address_of_the_proxy_blocks_the_firewall_before_a_rule_opens_it(string listener, string shown)
    {
        // Arrange
        using GuestScenario host = new();
        host.Listeners.Add(IPEndPoint.Parse(listener));

        // Act
        var apply = await host.Apply();
        var plan = await host.Plan();

        // Assert
        var expected = $"Another program listens on {shown}, and the proxy of the guest needs 172.30.5.1:3128. Stop that listener, and run the command again.";
        apply.BlockedReason("firewall").ShouldBe(expected);
        plan.BlockedReason("firewall").ShouldBe(expected);
        host.Changes.ShouldNotContain(static line => line.StartsWith("ufw ", StringComparison.Ordinal) || line.StartsWith("incus network acl ", StringComparison.Ordinal));
        host.Read("etc/squid/guest-sandbox.conf").ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_plan_without_a_bridge_names_a_listener_on_every_address()
    {
        // Arrange
        using GuestScenario host = new();
        host.Listeners.Add(new IPEndPoint(IPAddress.Any, 3128));

        // Act
        var plan = await host.Plan();

        // Assert
        plan.BlockedReason("firewall").ShouldBe(
            "Another program listens on 0.0.0.0:3128, and the proxy of the guest needs port 3128 of the bridge. Stop that listener, and run the command again.");
        host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("172.30.5.1:3129")]
    [InlineData("127.0.0.1:3128")]
    [InlineData("[::1]:3128")]
    public async Task A_listener_elsewhere_does_not_block_the_proxy(string listener)
    {
        // Arrange
        using GuestScenario host = new();
        host.Listeners.Add(IPEndPoint.Parse(listener));

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
    }

    [LinuxFact]
    public async Task The_running_proxy_does_not_block_itself()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Listeners.Add(IPEndPoint.Parse("172.30.5.1:3128"));
        host.WriteSource("files/policy.json", """{ "allowedDomains": ["other.example.org"] }""");

        // Act
        var report = await host.Apply();

        // Assert
        report.Step("proxy").Observed.Kind.ShouldBe(ObservationKind.Changes, report.Problems());
        host.Read("etc/squid/guest-sandbox.conf").ShouldNotBeNull().ShouldContain("other.example.org", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_proxy_that_runs_with_another_port_does_not_own_the_listener()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Write("etc/squid/guest-sandbox.conf", "http_port 172.30.5.1:3127\n");
        host.Listeners.Add(IPEndPoint.Parse("172.30.5.1:3128"));

        // Act
        var plan = await host.Plan();

        // Assert
        plan.BlockedReason("firewall").ShouldStartWith("Another program listens on 172.30.5.1:3128", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_proxy_that_starts_again_and_again_does_not_own_the_listener()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.ActiveState = "activating";
        host.Listeners.Add(IPEndPoint.Parse("172.30.5.1:3128"));

        // Act
        var plan = await host.Plan();

        // Assert
        plan.BlockedReason("firewall").ShouldStartWith("Another program listens on 172.30.5.1:3128", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_listener_beside_the_default_proxy_service_is_found_once_that_service_is_off(bool isOfService)
    {
        // Arrange
        using GuestScenario host = new();
        host.Units.Add("squid.service");
        host.Listeners.Add(new IPEndPoint(IPAddress.IPv6Any, 3128));
        host.Disabled = _ =>
        {
            if (isOfService)
            {
                host.Listeners.Clear();
            }
        };

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBe(isOfService, report.Problems());
        var isWritten = host.Read("etc/squid/guest-sandbox.conf") is not null;
        isWritten.ShouldBe(isOfService);
        report.Step("proxy").Executions[^1].Detail.ShouldBe(
            isOfService ? null : "error: Another program listens on [::]:3128, and the proxy of the guest needs 172.30.5.1:3128. Stop that listener, and run the command again.");
    }

    [LinuxFact]
    public async Task A_listener_that_appears_before_a_stopped_proxy_is_enabled_again_stops_the_start()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Units.Clear();
        host.Units.Add("squid.service");
        host.Disabled = _ => host.Listeners.Add(IPEndPoint.Parse("172.30.5.1:3128"));

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("proxy").ShouldBe(
            "error: Another program listens on 172.30.5.1:3128, and the proxy of the guest needs 172.30.5.1:3128. Stop that listener, and run the command again.");
        host.Units.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_listener_that_appears_before_the_rules_of_the_firewall_change_stops_the_change()
    {
        // Arrange
        using GuestScenario host = new();
        host.Answers = line =>
        {
            if (line == "ufw status" && host.Listeners.Count == 0)
            {
                host.Listeners.Add(IPEndPoint.Parse("172.30.5.1:3128"));
            }

            return null;
        };

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("firewall").ShouldStartWith("error: Another program listens on 172.30.5.1:3128", StringComparison.Ordinal);
        host.Changes.ShouldNotContain(static line => line.StartsWith("ufw ", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task What_a_failed_program_says_is_shown_escaped()
    {
        // Arrange
        using GuestScenario host = new();
        host.Answers = static line => line == "incus query /1.0/storage-pools" ? new ProcessOutput(1, string.Empty, "bad\u001b]0;title\u0007\nnext \u202e") : null;

        // Act
        var report = await host.Plan();

        // Assert
        report.BlockedReason("storage").ShouldBe(
            "'incus query /1.0/storage-pools' failed with exit code 1, so nothing was changed. bad\\u001B]0;title\\u0007\\u000Anext \\u202E");
    }

    [LinuxTheory]
    [InlineData("ipv4.nat", "true", "has the setting ipv4.nat 'true' and not 'false'")]
    [InlineData("ipv4.routing", null, "has the setting ipv4.routing '' and not 'false'")]
    [InlineData("ipv6.address", "fd42::1/64", "has the setting ipv6.address 'fd42::1/64' and not 'none'")]
    [InlineData("dns.mode", "managed", "has the setting dns.mode 'managed' and not 'none'")]
    [InlineData("raw.dnsmasq", "port=53\u001b[2J", "has the setting raw.dnsmasq 'port=53\\u001B[2J' and not 'port=0'")]
    [InlineData("ipv4.firewall", "false", "has the setting ipv4.firewall 'false' and not ''")]
    [InlineData("bridge.external_interfaces", "eth0", "has the setting bridge.external_interfaces 'eth0' and not ''")]
    [InlineData("security.acls", "open", "has the setting security.acls 'open' and not ''")]
    [InlineData("tunnel.site.protocol", "vxlan", "has the setting tunnel.site.protocol 'vxlan' and not ''")]
    public async Task A_present_bridge_that_does_not_isolate_the_guest_stops_the_run(string key, string? value, string problem)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var host = await GuestScenario.Converged();
        host.Objects["/1.0/networks/sandboxbr0"]["config"]![key] = value;
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("bridge").ShouldStartWith($"The bridge sandboxbr0 {problem}", StringComparison.Ordinal);
        report.BlockedReason("bridge").ShouldContain($"sudo incus network set sandboxbr0 {key}=", StringComparison.Ordinal);
        host.Changes.Length.ShouldBe(before);
    }

    [LinuxTheory]
    [InlineData("Status: inactive", "ufw is not active, so nothing on the host refuses the other traffic of the guest. Enable it first, for example with the ufw command of this tool.")]
    [InlineData("Status: \u001b[2J", "ufw printed a status that is not understood.")]
    public async Task A_firewall_that_is_not_active_stops_the_run(string status, string problem)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.FirewallStatus = status;

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("firewall").ShouldBe(problem);
    }

    [LinuxTheory]
    [InlineData("53 ALLOW Anywhere", "53 (v6) ALLOW Anywhere (v6)")]
    [InlineData("Anywhere on sandboxbr0 DENY Anywhere", "53 ALLOW Anywhere")]
    [InlineData("67/udp on sandboxbr0 ALLOW Anywhere", "53/udp LIMIT 172.16.0.0/12")]
    [InlineData("53 on sandbox+ ALLOW Anywhere", "Anywhere on sandboxbr0 DENY Anywhere")]
    public async Task The_guest_is_refused_before_any_rule_that_would_open_the_host_to_it(string first, string second)
    {
        // Arrange
        using GuestScenario host = new();
        host.Firewall.AddRange([first, second]);

        // Act
        var plan = await host.Plan();
        var apply = await host.Apply();
        var again = await host.Plan();

        // Assert
        plan.Step("firewall").Observed.Descriptions().ShouldBe(
        [
            "put these ufw rules before every other one: allow in on sandboxbr0 to any port 67 proto udp; allow in on sandboxbr0 to any port 3128 proto tcp; deny in on sandboxbr0",
        ]);
        apply.IsComplete.ShouldBeTrue(apply.Problems());
        host.Firewall[..3].ShouldBe(["67/udp on sandboxbr0 ALLOW Anywhere", "3128/tcp on sandboxbr0 ALLOW Anywhere", "Anywhere on sandboxbr0 DENY Anywhere"]);
        again.Step("firewall").Observed.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [LinuxTheory]
    [InlineData("22/tcp on eth0 ALLOW Anywhere")]
    [InlineData("Anywhere DENY 192.0.2.7")]
    [InlineData("53 ALLOW OUT Anywhere")]
    [InlineData("53 on sandboxbr0 ALLOW FWD Anywhere")]
    public async Task A_rule_that_opens_nothing_to_the_guest_may_come_first(string row)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Firewall.Insert(0, row);

        // Act
        var report = await host.Plan();

        // Assert
        report.Step("firewall").Observed.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [LinuxFact]
    public async Task An_earlier_rule_for_ipv6_only_is_found_too()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Firewall.Insert(3, "53 (v6) ALLOW Anywhere (v6)");

        // Act
        var report = await host.Plan();

        // Assert
        report.Step("firewall").Observed.Kind.ShouldBe(ObservationKind.Changes);
    }

    [LinuxTheory]
    [InlineData("Anywhere on sandboxbr0 ALLOW Anywhere")]
    [InlineData("67/udp on sandboxbr0 DENY Anywhere")]
    public async Task A_rule_for_the_same_traffic_that_ufw_keeps_instead_stops_the_run(string row)
    {
        // Arrange
        using GuestScenario host = new();
        host.Firewall.Add(row);

        // Act
        var report = await host.Apply();

        // Assert
        report.BlockedReason("firewall").ShouldBe(
            $"ufw has the rule '{row}', and it adds no second rule for the same traffic. Delete that rule, and run this command again.");
        host.Firewall.ShouldBe([row]);
    }

    [LinuxTheory]
    [InlineData("3128/tcp", "3128/tcp (v6)", "ufw prepend allow in on sandboxbr0 to any port 3128 proto tcp")]
    [InlineData("67/udp", "67/udp (v6)", "ufw prepend allow in on sandboxbr0 to any port 67 proto udp")]
    [InlineData("Anywhere (v6)", null, "ufw prepend deny in on sandboxbr0")]
    public async Task Only_the_missing_rule_is_added_while_the_others_are_right(string target, string? further, string command)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Firewall.RemoveAll(row => row.StartsWith(target + " on", StringComparison.Ordinal) || (further is not null && row.StartsWith(further, StringComparison.Ordinal)));
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes[before..].ShouldBe([command]);
    }

    [LinuxFact]
    public async Task An_allowing_rule_below_the_refusing_one_moves_alone()
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Firewall.Reverse(1, 2);
        var before = host.Changes.Length;

        // Act
        var report = await host.Apply();

        // Assert
        report.IsComplete.ShouldBeTrue(report.Problems());
        host.Changes[before..].ShouldBe(
            ["ufw delete allow in on sandboxbr0 to any port 3128 proto tcp", "ufw prepend allow in on sandboxbr0 to any port 3128 proto tcp"]);
    }

    [LinuxTheory]
    [InlineData("ufw prepend deny", "The rule 'deny in on sandboxbr0' is present, but not before every other one. Run this command again.")]
    [InlineData("ufw ", "The rule 'deny in on sandboxbr0' may be missing. Add it with 'sudo ufw prepend deny in on sandboxbr0'.")]
    public async Task A_refusing_rule_that_cannot_move_is_added_back_and_the_message_names_the_state(string failing, string state)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(failing);
        using var host = await GuestScenario.Converged();
        host.Firewall.Insert(0, "53 ALLOW Anywhere");
        host.Answers = line => line.StartsWith(failing, StringComparison.Ordinal) && line.Contains("deny", StringComparison.Ordinal) && !line.StartsWith("ufw delete ", StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "ERROR: problem running")
            : null;

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("firewall").ShouldEndWith(state, StringComparison.Ordinal);
        host.Firewall.Contains("Anywhere on sandboxbr0 DENY Anywhere").ShouldBe(failing != "ufw ");
    }

    [LinuxFact]
    public async Task A_canceled_run_never_ends_between_the_removal_and_the_return_of_the_refusing_rule()
    {
        // Arrange
        using CancellationTokenSource source = new();
        using var host = await GuestScenario.Converged();
        host.Firewall.Insert(0, "53 ALLOW Anywhere");
        host.Cancellation = source.Token;
        host.Answers = line =>
        {
            if (line == "ufw delete deny in on sandboxbr0")
            {
                source.Cancel();
            }

            return null;
        };
        Func<Task> apply = async () => await host.Apply();

        // Act
        await apply.ShouldThrow<OperationCanceledException>();

        // Assert
        host.Firewall[0].ShouldBe("Anywhere on sandboxbr0 DENY Anywhere");
    }

    [LinuxTheory]
    [InlineData("deny", true)]
    [InlineData("reject", true)]
    [InlineData("allow", false)]
    [InlineData("\u001b[2J", false)]
    public async Task Incoming_traffic_that_no_rule_names_must_be_refused(string policy, bool isRight)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.FirewallPolicy = policy;

        // Act
        var report = await host.Plan();

        // Assert
        report.IsBlocked.ShouldBe(!isRight);
        report.Step("firewall").Observed.Reason.ShouldBe(isRight
            ? null
            : "ufw does not refuse incoming traffic by default, so traffic that no rule names, also over IPv6, reaches the host. Allow what you use first, such as SSH. Then run 'sudo ufw default deny incoming' and this command again.");
    }

    [LinuxTheory]
    [InlineData(0, true)]
    [InlineData(4, true)]
    [InlineData(6, false)]
    public async Task A_row_that_is_not_understood_stops_the_run_before_the_refusing_rule_only(int index, bool isBlocked)
    {
        // Arrange
        using var host = await GuestScenario.Converged();
        host.Firewall.Insert(index, "53/udp BLOCK Anywhere");

        // Act
        var report = await host.Plan();

        // Assert
        report.Step("firewall").Observed.Reason.ShouldBe(isBlocked
            ? "ufw prints the rule '53/udp BLOCK Anywhere' before 'deny in on sandboxbr0', and it is not understood, so it may let the guest in. Move it behind that rule or delete it, and run this command again."
            : null);
    }

    [LinuxFact]
    public async Task A_rule_that_ufw_did_not_put_first_fails_the_run()
    {
        // Arrange
        using GuestScenario host = new();
        host.Firewall.Add("53 ALLOW Anywhere");
        host.Answers = static line => line.StartsWith("ufw prepend deny ", StringComparison.Ordinal) ? new ProcessOutput(0, "Skipping inserting existing rule\n") : null;

        // Act
        var report = await host.Apply();

        // Assert
        report.FailureOf("firewall").ShouldContain("ufw did not put the rules of the bridge first, so the guest could reach the host.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task The_routes_of_every_table_are_read()
    {
        // Arrange
        using GuestScenario host = new();

        // Act
        await host.Plan();

        // Assert
        host.Observer.Runs.First(static run => run.FileName == "/usr/sbin/ip").Arguments.ShouldBe(["-4", "-json", "route", "show", "table", "all"]);
    }
}
