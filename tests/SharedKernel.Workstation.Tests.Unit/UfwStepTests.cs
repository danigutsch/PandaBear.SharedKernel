namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="UfwStep"/> converges ufw rules.</summary>
[Trait(TestTraitNames.CapabilityName, "Ufw")]
public sealed class UfwStepTests
{
    private static readonly UfwRule Web = new("8443/tcp", "allow", ["ExampleWeb"]);
    private static readonly UfwRule Media = new("9000:9010/udp", "limit");

    [Theory]
    [InlineData("8443/tcp                   ALLOW       Anywhere")]
    [InlineData("ExampleWeb                 ALLOW       Anywhere                   # a comment")]
    public async Task An_active_rule_for_the_port_or_an_alias_needs_no_change(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row);

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Fact]
    public async Task A_rule_that_is_missing_only_for_ipv6_is_planned_when_ufw_handles_ipv6()
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: true, "8443/tcp ALLOW Anywhere");

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Descriptions().ShouldBe(["add the ufw rule allow 8443/tcp"]);
        host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_adds_the_missing_rules_and_enables_ufw_last()
    {
        // Arrange
        using var host = UfwScenario.Inactive();

        // Act
        var report = await StepRun.Apply(host.Step(Web, Media));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe(["allow 8443/tcp", "limit 9000:9010/udp", "--force enable"]);
    }

    [Fact]
    public async Task A_running_ufw_that_does_not_start_with_the_host_is_enabled()
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, "8443/tcp ALLOW Anywhere");
        host.Write("etc/ufw/ufw.conf", "ENABLED=no\n");

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Descriptions().ShouldBe(["enable ufw"]);
    }

    [Fact]
    public async Task A_rule_that_cannot_be_added_keeps_ufw_disabled()
    {
        // Arrange
        using var host = UfwScenario.Inactive();
        host.AddResult = new ProcessOutput(1, string.Empty, "ERROR: Bad port");

        // Act
        var report = await StepRun.Apply(host.Step(Web));

        // Assert
        report.Failure().ShouldBe("error: ufw allow 8443/tcp failed with exit code 1. ERROR: Bad port");
        host.Changes.ShouldBe(["allow 8443/tcp"]);
    }

    [Theory]
    [InlineData("8443/tcp DENY Anywhere")]
    [InlineData("8443 ALLOW Anywhere")]
    [InlineData("ExampleWeb LIMIT Anywhere")]
    [InlineData("Anywhere DENY Anywhere")]
    [InlineData("Anywhere/tcp REJECT Anywhere")]
    public async Task An_earlier_rule_for_the_same_traffic_blocks_the_step(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW Anywhere");

        // Act
        var report = await StepRun.Apply(host.Step(Web));

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain($"The existing ufw rule \"{row}\" conflicts with allow 8443/tcp.", StringComparison.Ordinal);
        host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_rule_with_another_action_blocks_a_disabled_ufw()
    {
        // Arrange
        using var host = UfwScenario.Inactive();
        host.Added = "Added user rules (see 'ufw status' for running firewall):\nufw deny 8443\n";

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Reason.ShouldContain("The existing ufw rule \"ufw deny 8443\" conflicts with allow 8443/tcp.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("IPV6=yes\nIPV6=no\n")]
    [InlineData("IPV6=maybe\n")]
    [InlineData("")]
    public async Task A_setting_that_is_not_clear_blocks_the_step(string defaults)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false);
        host.Write("etc/default/ufw", defaults);

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Reason.ShouldBe("/etc/default/ufw must set IPV6 once, to yes or no.");
    }

    [Fact]
    public async Task A_host_without_ufw_blocks_the_step_and_runs_nothing()
    {
        // Arrange
        using var host = UfwScenario.Inactive();
        host.Remove("usr/sbin/ufw");

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Reason.ShouldBe("ufw is not installed: /usr/sbin/ufw does not exist.");
        host.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("8443", "allow", "rules[0].port must be")]
    [InlineData("0/tcp", "allow", "rules[0].port must be")]
    [InlineData("9010:9000/udp", "allow", "rules[0].port must be")]
    [InlineData("8443/sctp", "allow", "rules[0].port must be")]
    [InlineData("8443/tcp", "--force", "rules[0].action must be")]
    public void An_invalid_rule_is_refused(string port, string action, string message)
    {
        // Arrange
        Action create = () => _ = new UfwStep(new UfwDeclaration([new UfwRule(port, action)]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rule_for_a_network_is_added_once_and_only_for_ipv4()
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: true);
        UfwRule local = new("8443/tcp", "allow", from: "192.0.2.0/24");

        // Act
        var report = await StepRun.Apply(host.Step(local));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Executions.ShouldHaveSingleItem().Description.ShouldBe("add the ufw rule allow 8443/tcp from 192.0.2.0/24");
        host.Changes.ShouldBe(["allow from 192.0.2.0/24 to any port 8443 proto tcp"]);
    }

    [Theory]
    [InlineData("8443/tcp DENY Anywhere")]
    [InlineData("8443/tcp ALLOW Anywhere")]
    [InlineData("8443 ALLOW 192.0.2.0/24")]
    [InlineData("8443/tcp DENY 192.0.2.7")]
    [InlineData("8443/tcp ALLOW 192.0.0.0/16")]
    [InlineData("Anywhere DENY 192.0.2.0/25")]
    public async Task An_earlier_rule_for_a_part_of_the_network_blocks_the_step(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW 192.0.2.0/24");

        // Act
        var observation = await StepRun.Plan(host.Step(new UfwRule("8443/tcp", "allow", from: "192.0.2.0/24")));

        // Assert
        observation.Reason.ShouldStartWith($"The existing ufw rule \"{row}\" conflicts with allow 8443/tcp from 192.0.2.0/24.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("8443/tcp on eth0 DENY Anywhere")]
    [InlineData("8443/tcp DENY Anywhere on eth0")]
    [InlineData("8443/tcp on eth0 ALLOW IN 192.0.2.0/24")]
    [InlineData("8000:9000/tcp DENY Anywhere")]
    [InlineData("80,8443/tcp DENY Anywhere")]
    [InlineData("8000:9000 ALLOW Anywhere")]
    [InlineData("198.51.100.7 8443/tcp DENY Anywhere")]
    [InlineData("198.51.100.7 DENY Anywhere")]
    [InlineData("Anywhere on eth0 DENY Anywhere")]
    [InlineData("8443/tcp DENY Anywhere 1024/tcp")]
    [InlineData("Example 8443 DENY Anywhere")]
    [InlineData("8443/tcp BLOCK Anywhere")]
    public async Task An_earlier_row_that_covers_the_port_in_any_shape_blocks_both_kinds_of_rules(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW Anywhere");
        using var local = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW 192.0.2.0/24");

        // Act
        var anywhere = await StepRun.Plan(host.Step(Web));
        var network = await StepRun.Plan(local.Step(new UfwRule("8443/tcp", "allow", from: "192.0.2.0/24")));

        // Assert
        anywhere.Reason!.ShouldStartWith($"The existing ufw rule \"{row}\" conflicts with allow 8443/tcp.", StringComparison.Ordinal);
        network.Reason!.ShouldStartWith($"The existing ufw rule \"{row}\" conflicts with allow 8443/tcp from 192.0.2.0/24.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sandboxbr0", true)]
    [InlineData("sandboxbr1", false)]
    [InlineData(null, false)]
    public async Task Only_the_rows_of_the_bridge_of_the_declared_guest_are_left_to_the_guest(string? bridge, bool isAccepted)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: true, "Anywhere on sandboxbr0 DENY Anywhere", "8443/tcp ALLOW Anywhere", "Anywhere (v6) on sandboxbr0 DENY Anywhere (v6)", "8443/tcp (v6) ALLOW Anywhere (v6)");
        using var disabled = UfwScenario.Inactive();
        disabled.Added = "Added user rules (see 'ufw status' for running firewall):\nufw deny in on sandboxbr0\n";
        (host.GuestBridge, disabled.GuestBridge) = (bridge, bridge);

        // Act
        var running = await StepRun.Plan(host.Step(Web));
        var stored = await StepRun.Plan(disabled.Step(Web));

        // Assert
        running.Kind.ShouldBe(isAccepted ? ObservationKind.Satisfied : ObservationKind.Blocked);
        stored.Kind.ShouldBe(isAccepted ? ObservationKind.Changes : ObservationKind.Blocked);
    }

    [Theory]
    [InlineData("8443/udp on eth0 DENY Anywhere")]
    [InlineData("8000:8100/tcp DENY Anywhere")]
    [InlineData("80,443/tcp DENY Anywhere")]
    [InlineData("8443/tcp DENY OUT Anywhere")]
    [InlineData("8443/tcp DENY FWD Anywhere")]
    [InlineData("8443/tcp (v6) DENY Anywhere (v6)")]
    [InlineData("Example Full DENY Anywhere")]
    [InlineData("8443/tcp DENY 198.51.100.0/24")]
    [InlineData("8443/tcp DENY 2001:db8::/32")]
    public async Task An_earlier_row_for_other_or_narrower_traffic_keeps_the_rule_satisfied(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW Anywhere (log)");

        // Act
        var observation = await StepRun.Plan(host.Step(Web));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Theory]
    [InlineData("ufw deny 8000:9000/tcp", false)]
    [InlineData("ufw deny in on eth0 to any port 8443 proto tcp", false)]
    [InlineData("ufw deny log from any to any port 80,8443 proto tcp comment 'example'", false)]
    [InlineData("ufw deny from any port 1024 to 198.51.100.7 port 8443", false)]
    [InlineData("ufw deny from any to any app 'Example 8443'", false)]
    [InlineData("ufw block 8443", false)]
    [InlineData("ufw deny out 8443/tcp", true)]
    [InlineData("ufw deny out on eth0 to any port 8443", true)]
    [InlineData("ufw route deny in on eth0 to any port 8443", true)]
    [InlineData("ufw deny 'Example Full'", true)]
    [InlineData("ufw deny 8443/udp", true)]
    public async Task A_stored_rule_that_covers_the_port_in_any_shape_keeps_ufw_disabled(string stored, bool isAccepted)
    {
        // Arrange
        using var host = UfwScenario.Inactive();
        host.Added = $"Added user rules (see 'ufw status' for running firewall):\n{stored}\n";

        // Act
        var anywhere = await StepRun.Plan(host.Step(Web));
        var network = await StepRun.Plan(host.Step(new UfwRule("8443/tcp", "allow", from: "192.0.2.0/24")));

        // Assert
        var expected = isAccepted ? ObservationKind.Changes : ObservationKind.Blocked;
        anywhere.Kind.ShouldBe(expected);
        network.Kind.ShouldBe(expected);
        host.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("8443/tcp DENY 198.51.100.0/24")]
    [InlineData("8443/udp DENY 192.0.2.0/24")]
    [InlineData("8443/tcp DENY 2001:db8::/32")]
    public async Task A_rule_for_other_traffic_does_not_matter_to_a_network(string row)
    {
        // Arrange
        using var host = UfwScenario.Active(ipv6: false, row, "8443/tcp ALLOW 192.0.2.0/24");

        // Act
        var observation = await StepRun.Plan(host.Step(new UfwRule("8443/tcp", "allow", from: "192.0.2.0/24")));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Theory]
    [InlineData("ufw allow 8443/tcp", false)]
    [InlineData("ufw deny from 192.0.2.0/25 to any port 8443", false)]
    [InlineData("ufw deny from 192.0.2.0/24 to any port 8443 proto tcp", false)]
    [InlineData("ufw allow from 192.0.2.0/24 to any port 8443 proto tcp", true)]
    [InlineData("ufw deny from 192.0.2.0/24 to any port 8443 proto udp", true)]
    [InlineData("ufw deny from 198.51.100.0/24 to any port 8443 proto tcp", true)]
    public async Task A_stored_rule_for_a_part_of_the_network_decides_whether_ufw_may_be_enabled(string stored, bool isAccepted)
    {
        // Arrange
        using var host = UfwScenario.Inactive();
        host.Added = $"Added user rules (see 'ufw status' for running firewall):\n{stored}\n";

        // Act
        var observation = await StepRun.Plan(host.Step(new UfwRule("8443/tcp", "allow", from: "192.0.2.0/24")));

        // Assert
        observation.Reason.ShouldBe(isAccepted
            ? null
            : $"The existing ufw rule \"{stored}\" conflicts with allow 8443/tcp from 192.0.2.0/24. Review the rules and their order, and then run again.");
    }

    [Theory]
    [InlineData("192.0.2.1/24")]
    [InlineData("192.0.2.1")]
    [InlineData("0.0.0.0/0")]
    [InlineData("2001:db8::/32")]
    [InlineData("example")]
    public void A_network_that_ufw_would_print_in_another_way_is_refused(string from)
    {
        // Arrange
        Action create = () => _ = new UfwStep(new UfwDeclaration([new UfwRule("8443/tcp", "allow", from: from)]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("rules[0].from must be an IPv4 network in CIDR notation", StringComparison.Ordinal);
    }

    [Fact]
    public void A_declaration_without_rules_is_refused_because_enabling_ufw_could_cut_the_connection()
    {
        // Arrange
        Action create = () => _ = new UfwStep(new UfwDeclaration([]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("rules must name at least one rule.", StringComparison.Ordinal);
    }
}
