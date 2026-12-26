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
