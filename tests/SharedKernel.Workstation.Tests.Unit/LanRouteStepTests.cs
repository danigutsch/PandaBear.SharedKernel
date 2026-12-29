using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when <see cref="LanRouteStep"/> adds its routing rule, and what it leaves alone.</summary>
[Trait(TestTraitNames.CapabilityName, "LanRoute")]
[SupportedOSPlatform("linux")]
public sealed class LanRouteStepTests
{
    private const string Other = "10.99.0.0/24";
    private const string Change = "keep the local network on the link of wlan0 with a routing rule of the priority 5000";

    [LinuxFact]
    public async Task A_plan_names_the_change_and_changes_nothing()
    {
        // Arrange
        using LanRouteScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBeNull();
        observation.Descriptions().ShouldBe([Change]);
        host.Runner.Runs.ShouldAllSatisfy(static run => run.FileName.ShouldNotBe("/usr/bin/sudo"));
    }

    [LinuxFact]
    public async Task An_apply_saves_the_rule_and_puts_it_into_the_kernel_as_root()
    {
        // Arrange
        using LanRouteScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Host.Changes.ShouldBe(["modify", "reapply"]);
        host.Runner.Runs.Where(static run => run.FileName == "/usr/bin/sudo").Select(static run => run.Arguments[^1])
            .ShouldBe([LanRouteHost.Given, "wlan0"]);
    }

    [LinuxFact]
    public async Task A_second_apply_changes_nothing()
    {
        // Arrange
        using LanRouteScenario host = new();
        _ = await StepRun.Apply(host.Step());

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.ShouldBeSatisfied();
        host.Host.Changes.ShouldBe(["modify", "reapply"]);
    }

    [LinuxTheory]
    [InlineData("", "reapply")]
    [InlineData(LanRouteHost.Active, "")]
    public async Task A_saved_rule_is_only_put_into_the_kernel_when_it_is_missing_there(string active, string changes)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.SavedRules = $"priority 40 from 10.1.0.0/16 table 9, {LanRouteHost.Saved}";
        host.Host.Rules = active;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        string.Join(',', host.Host.Changes).ShouldBe(changes);
    }

    [LinuxTheory]
    [InlineData("the overlay is off")]
    [InlineData("the overlay has no route")]
    [InlineData("the overlay has the route on another device")]
    [InlineData("the network is not on a link")]
    [InlineData("the network is behind a gateway")]
    [InlineData("the address is in another network")]
    public async Task A_host_whose_local_traffic_does_not_need_the_rule_matches(string state)
    {
        // Arrange
        using LanRouteScenario host = new();
        _ = state switch
        {
            "the overlay is off" => host.Host.OverlayRule = string.Empty,
            "the overlay has no route" => host.Host.OverlayRoutes = string.Empty,
            "the overlay has the route on another device" => host.Host.OverlayRoutes = $$"""[{"dst":"{{LanRouteHost.Prefix}}","dev":"other0"}]""",
            "the network is not on a link" => host.Host.LinkRoutes = "[]",
            "the network is behind a gateway" => host.Host.LinkRoutes = $$"""[{"dst":"{{LanRouteHost.Prefix}}","gateway":"10.0.0.1","dev":"wlan0","protocol":"static"}]""",
            _ => host.Host.Address = "10.99.0.2",
        };
        var step = host.Step();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.ShouldBeSatisfied();
        step.Notes.ShouldBeEmpty();
        host.Runner.Runs.ShouldNotBeEmpty();
        host.Runner.Runs.ShouldAllSatisfy(static run => run.FileName.ShouldBe("/usr/sbin/ip"));
    }

    [LinuxFact]
    public async Task A_prefix_that_was_not_delivered_yet_is_noted_and_needs_no_change()
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Remove("lan/prefix");
        var step = host.Step();

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.ShouldBeSatisfied();
        step.Notes.ShouldBe(["lan/prefix does not exist, so this host has no local network to keep on its link."]);
        host.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData("\n")]
    public async Task An_empty_prefix_file_means_that_the_host_has_no_local_network(string content)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Write("lan/prefix", content);
        var step = host.Step();

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.ShouldBeSatisfied();
        step.Notes.ShouldBeEmpty();
        host.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("no nmcli", "/usr/bin/nmcli does not exist, so nothing keeps the local network on the link of wlan0.")]
    [InlineData("not running", "NetworkManager does not run, so nothing keeps the local network on the link of wlan0.")]
    [InlineData("no connection", "NetworkManager has no active connection for wlan0, so nothing keeps the local network on its link.")]
    public async Task A_host_without_a_connection_of_network_manager_is_noted_and_not_changed(string state, string note)
    {
        // Arrange
        using LanRouteScenario host = new();
        if (state == "no nmcli")
        {
            host.Remove("usr/bin/nmcli");
        }

        host.Host.Connections = state == "not running" ? new ProcessOutput(8, string.Empty, "Error: NetworkManager is not running.") : new ProcessOutput(0, "\n");
        var step = host.Step();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.ShouldBeSatisfied();
        step.Notes.ShouldBe([note]);
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("""{"priority":5000,"src":"all","dst":"10.99.0.0","dstlen":24,"table":"main","suppress_prefixlen":23}""")]
    [InlineData("""{"priority":5000,"src":"all","dst":"10.20.30.0","dstlen":24,"table":"9","suppress_prefixlen":23}""")]
    [InlineData("""{"priority":5000,"src":"10.1.0.0","srclen":16,"dst":"10.20.30.0","dstlen":24,"table":"main","suppress_prefixlen":23}""")]
    [InlineData("""{"priority":5000,"src":"all","dst":"10.20.30.0","dstlen":24,"fwmark":"0x1","table":"main","suppress_prefixlen":23}""")]
    [InlineData("""{"priority":5000,"not":null,"src":"all","dst":"10.20.30.0","dstlen":24,"table":"main","suppress_prefixlen":23}""")]
    [InlineData("""{"priority":5000,"src":"all","dst":"10.20.30.0","dstlen":24,"table":"main","suppress_prefixlen":"$(id)"}""")]
    [InlineData($"{LanRouteHost.Active},{LanRouteHost.Active}")]
    public async Task Another_active_rule_at_the_priority_is_never_overwritten(string rules)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.Rules = rules;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe("Another routing rule of the host has the priority 5000, and was kept. Remove it, or declare another priority.");
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData($"priority 5000 to {Other} suppress_prefixlength 23 table 254")]
    [InlineData($"priority 5000 to {Other} table 254")]
    [InlineData($"priority 5000 to {LanRouteHost.Prefix} suppress_prefixlength 23 table 9")]
    [InlineData($"priority 5000 to {LanRouteHost.Prefix} suppress_prefixlength $(id) table 254")]
    [InlineData($"priority 5000 not to {LanRouteHost.Prefix} suppress_prefixlength 23 table 254")]
    [InlineData($"from 10.1.0.0/16 priority 5000 to {LanRouteHost.Prefix} suppress_prefixlength 23 table 254")]
    [InlineData($"{LanRouteHost.Saved}, {LanRouteHost.Saved}")]
    public async Task Another_saved_rule_at_the_priority_is_never_overwritten(string rules)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.SavedRules = rules;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(
            "The connection of wlan0 stores another routing rule with the priority 5000, which was kept. Remove it, or declare another priority.");
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("a refused query", "nmcli connection show failed with exit code 1. broken")]
    [InlineData("two links", "The local network is on several links, so the rule has no single connection.")]
    [InlineData("an unsafe link", "ip printed a name that is not one of a network interface.")]
    [InlineData("two connections", "NetworkManager printed no single connection for wlan0.")]
    [InlineData("no UUID", "NetworkManager printed no single connection for wlan0.")]
    [InlineData("a sign in the UUID", "NetworkManager printed no single connection for wlan0.")]
    [InlineData("a space after the UUID", "NetworkManager printed no single connection for wlan0.")]
    [InlineData("a late priority", "The table 77 has a routing rule that comes before the priority 5000. Declare a lower priority.")]
    [InlineData("no JSON", "ip rule show printed something else than a JSON list.")]
    [InlineData("no ip", "/usr/sbin/ip does not exist, so the routes of the host cannot be read.")]
    public async Task A_state_that_is_not_understood_blocks_the_step(string state, string reason)
    {
        // Arrange
        using LanRouteScenario host = new();
        switch (state)
        {
            case "a refused query":
                host.Host.Connections = new ProcessOutput(1, string.Empty, "broken");
                break;
            case "two links":
                host.Host.LinkRoutes = $"[{LanRouteHost.Link("wlan0")[1..^1]},{LanRouteHost.Link("eth0")[1..^1]}]";
                break;
            case "an unsafe link":
                host.Host.LinkRoutes = LanRouteHost.Link("--help");
                break;
            case "two connections":
                host.Host.Connections = new ProcessOutput(0, $"{LanRouteHost.Profile}:wlan0\n{LanRouteHost.OtherProfile}:wlan0\n");
                break;
            case "no UUID":
                host.Host.Connections = new ProcessOutput(0, "--help:wlan0\n");
                break;
            case "a sign in the UUID":
                host.Host.Connections = new ProcessOutput(0, "+1111111-2222-3333-4444-555555555555:wlan0\n");
                break;
            case "a space after the UUID":
                host.Host.Connections = new ProcessOutput(0, $"{LanRouteHost.Profile} :wlan0\n");
                break;
            case "a late priority":
                host.Host.OverlayRule = """{"priority":4000,"src":"all","table":"77"}""";
                break;
            case "no JSON":
                host.Host.OverlayRule = "broken";
                break;
            default:
                host.Remove("usr/sbin/ip");
                break;
        }

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(reason);
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_rule_that_an_older_network_manager_prints_in_another_order_is_recognized()
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.SavedRules = LanRouteHost.Given;
        host.Host.Rules = LanRouteHost.Active;

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.ShouldBeSatisfied();
    }

    [LinuxTheory]
    [InlineData("10.0.0.0/8", "10.20.30.7", 7)]
    [InlineData("10.20.0.0/16", "10.20.30.7", 15)]
    [InlineData("192.168.7.4/30", "192.168.7.5", 29)]
    public async Task The_rule_skips_every_route_that_is_wider_than_the_prefix(string network, string address, int limit)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Deliver(network);
        host.Host.Address = address;

        // Act
        var report = await StepRun.Apply(host.Step());
        var observation = await StepRun.Plan(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Runner.Runs.First(static run => run.FileName == "/usr/bin/sudo").Arguments[^1].ShouldBe($"priority 5000 to {network} table 254 suppress_prefixlength {limit}");
        observation.ShouldBeSatisfied();
    }

    [LinuxTheory]
    [InlineData("table 254")]
    [InlineData("suppress_prefixlength 0 table 254")]
    [InlineData("table 254 suppress_prefixlength 0")]
    [InlineData("suppress_prefixlength 22 table 254")]
    [InlineData("suppress_prefixlength 24 table 254")]
    public async Task A_saved_rule_with_another_limit_blocks_with_the_commands_that_remove_it(string end)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.SavedRules = $"priority 5000 to {LanRouteHost.Prefix} {end}";
        host.Host.Rules = LanRouteHost.ActiveWithoutLimit;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(
            "The connection of wlan0 stores the routing rule with the priority 5000 without the suppress_prefixlength that the command sets, so it can send the traffic for the prefix to the gateway of another network. "
            + $"Remove it with sudo nmcli connection modify uuid {LanRouteHost.Profile} -ipv4.routing-rules \"priority 5000 to <prefix> {end}\" and sudo nmcli device reapply wlan0, and run the command again.");
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("on the local network", null)]
    [InlineData("on the local network", 0)]
    [InlineData("on the local network", 24)]
    [InlineData("on another network", null)]
    [InlineData("on another network", 0)]
    [InlineData("without the overlay", null)]
    [InlineData("without NetworkManager", null)]
    public async Task An_active_rule_with_another_limit_blocks_on_every_network(string state, int? limit)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.Rules = limit is null ? LanRouteHost.ActiveWithoutLimit : LanRouteHost.Active.Replace(":23}", $":{limit}}}", StringComparison.Ordinal);
        host.Host.LinkRoutes = state == "on another network" ? "[]" : host.Host.LinkRoutes;
        host.Host.OverlayRule = state == "without the overlay" ? string.Empty : host.Host.OverlayRule;
        host.Host.Connections = state == "without NetworkManager" ? new ProcessOutput(8, string.Empty) : host.Host.Connections;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(
            "The host has the routing rule with the priority 5000 without the suppress_prefixlength that the command sets, so it can send the traffic for the prefix to the gateway of another network. "
            + "Find its connection with nmcli -g ipv4.routing-rules connection show uuid <uuid>, remove it with sudo nmcli connection modify uuid <uuid> -ipv4.routing-rules "
            + $"\"priority 5000 to <prefix> table 254{(limit is null ? string.Empty : $" suppress_prefixlength {limit}")}\" and sudo nmcli device reapply <interface>, and run the command again.");
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_prefix_that_is_delivered_after_the_plan_is_the_one_that_is_saved()
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Deliver("10.20.0.0/16");

        // Act
        var report = await StepRun.ApplyAfter(host.Step(), () => host.Deliver(LanRouteHost.Prefix));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Host.SavedRules.ShouldBe(LanRouteHost.Saved);
    }

    [LinuxTheory]
    [InlineData("a saved rule", "The connection of wlan0 stores another routing rule with the priority 5000, which was kept. Remove it, or declare another priority.")]
    [InlineData("an active rule", "Another routing rule of the host has the priority 5000, and was kept. Remove it, or declare another priority.")]
    [InlineData("another connection", "The network changed meanwhile, and nothing was changed. Run the command again.")]
    [InlineData("another network", "The network changed meanwhile, and nothing was changed. Run the command again.")]
    public async Task A_host_that_changes_after_the_plan_is_not_changed(string state, string reason)
    {
        // Arrange
        using LanRouteScenario host = new();

        // Act
        var report = await StepRun.ApplyAfter(host.Step(), () =>
        {
            host.Host.SavedRules = state == "a saved rule" ? $"priority 5000 to {Other} table 254" : string.Empty;
            host.Host.Rules = state == "an active rule" ? """{"priority":5000,"src":"all","table":"9"}""" : string.Empty;
            host.Host.Connections = state == "another connection" ? new ProcessOutput(0, $"{LanRouteHost.OtherProfile}:wlan0\n") : host.Host.Connections;
            host.Host.LinkRoutes = state == "another network" ? "[]" : host.Host.LinkRoutes;
        });

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Failure().ShouldBe($"error: {reason}");
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_rule_that_another_run_added_after_the_plan_needs_no_change()
    {
        // Arrange
        using LanRouteScenario host = new();

        // Act
        var report = await StepRun.ApplyAfter(host.Step(), () => (host.Host.SavedRules, host.Host.Rules) = (LanRouteHost.Saved, LanRouteHost.Active));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Host.Changes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("the rule is dropped")]
    [InlineData("the connection changes")]
    [InlineData("the network is left")]
    public async Task An_apply_that_did_not_persist_fails(string end)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.Reapplying = () =>
        {
            host.Host.Rules = end == "the rule is dropped" ? string.Empty : LanRouteHost.Active;
            host.Host.LinkRoutes = end == "the network is left" ? "[]" : host.Host.LinkRoutes;
            host.Host.Connections = end == "the connection changes" ? new ProcessOutput(0, $"{LanRouteHost.OtherProfile}:wlan0\n") : host.Host.Connections;
        };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Failure().ShouldBe("error: NetworkManager did not keep the rule, or the network changed meanwhile. Run the command again.");
        host.Host.Changes.ShouldBe(["modify", "reapply"]);
    }

    [LinuxFact]
    public async Task A_refused_change_fails_without_the_prefix()
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.Refusal = new ProcessOutput(2, string.Empty, $"Error: failed to modify: '{LanRouteHost.Given}' is not allowed");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: nmcli connection modify failed with exit code 2. Error: failed to modify: 'priority 5000 to <prefix> table 254 suppress_prefixlength 23' is not allowed");
    }

    [LinuxTheory]
    [InlineData("0.0.0.0/0")]
    [InlineData("10.0.0.0/7")]
    [InlineData("10.20.30.0/31")]
    [InlineData("10.20.30.0")]
    [InlineData("10.20.30.1/24")]
    [InlineData("10.20.30.0/024")]
    [InlineData("10.20.030.0/24")]
    [InlineData("10.20.30.0/24\0")]
    [InlineData(" 10.20.30.0/24")]
    [InlineData("10.20.30.0/24 table 1")]
    [InlineData("10.20.30.0/24\n10.20.31.0/24")]
    [InlineData("172.0.0.0/8")]
    [InlineData("172.32.0.0/16")]
    [InlineData("192.0.0.0/8")]
    [InlineData("192.0.2.0/24")]
    [InlineData("100.64.0.0/10")]
    [InlineData("fd00::/64")]
    [InlineData("--help")]
    public async Task A_prefix_that_is_not_one_private_network_starts_no_program_and_is_not_quoted(string content)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Write("lan/prefix", content);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldBe(
            "lan/prefix must hold one private IPv4 network of RFC 1918 in CIDR notation, from /8 to /30 and without host bits, and nothing else.");
        host.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("10.0.0.0/8")]
    [InlineData("172.16.0.0/12")]
    [InlineData("172.31.4.0/22")]
    [InlineData("192.168.0.0/16")]
    [InlineData("192.168.7.4/30\n")]
    public async Task Each_private_range_is_accepted(string content)
    {
        // Arrange
        using LanRouteScenario host = new();
        host.Host.OverlayRule = string.Empty;
        host.Write("lan/prefix", content);

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.ShouldBeSatisfied();
        host.Runner.Runs.ShouldHaveSingleItem();
    }

    [LinuxTheory]
    [InlineData("a link")]
    [InlineData("a file for others")]
    [InlineData("a directory for others")]
    public async Task A_prefix_file_that_is_not_private_starts_no_program(string state)
    {
        // Arrange
        using LanRouteScenario host = new();
        switch (state)
        {
            case "a link":
                host.Write("other", LanRouteHost.Prefix);
                host.Remove("lan/prefix");
                File.CreateSymbolicLink(host.PrefixFile, "../other");
                break;
            case "a file for others":
                File.SetUnixFileMode(host.PrefixFile, HomeFileModes.OwnerOnly | UnixFileMode.OtherRead);
                break;
            default:
                File.SetUnixFileMode(Path.GetDirectoryName(host.PrefixFile)!, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);
                break;
        }

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        host.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public void An_invalid_declaration_is_refused()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder();
        Action create = () => _ = new LanRouteStep(new LanRouteDeclaration("lan/prefix", 254, "overlay0", 5000), Path.GetTempPath(), runner, runner);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("declaration");
        exception.Message.ShouldStartWith("overlayTable must be", StringComparison.Ordinal);
    }
}
