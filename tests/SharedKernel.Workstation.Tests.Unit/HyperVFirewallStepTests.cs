namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="HyperVFirewallStep"/> converges rules and which hosts it refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "HyperVFirewall")]
public sealed class HyperVFirewallStepTests
{
    [Fact]
    public async Task A_rule_for_the_current_address_needs_no_change()
    {
        // Arrange
        var host = new HyperVScenario().With(HyperVScenario.Stored with { LocalAddresses = ["198.51.100.7/32"], Protocol = "6", Enabled = "1", Source = "1", Status = "1" });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Theory]
    [InlineData("198.51.100.0/24", "198.51.100.0/255.255.255.0")]
    [InlineData("198.0.0.0/10", "198.0.0.0/255.192.0.0")]
    [InlineData("0.0.0.0/0", "0.0.0.0/0.0.0.0")]
    [InlineData("2001:db8:1::/48", "2001:db8:1::/48")]
    public async Task A_range_that_windows_returns_with_a_mask_is_the_declared_one(string declared, string returned)
    {
        // Arrange
        string[] ranges = [declared, "198.51.100.7/32"];
        var stored = HyperVScenario.Stored with { RemoteAddresses = [returned, "198.51.100.7/255.255.255.255"] };
        HyperVScenario host = new() { Ranges = ranges };
        host.Persistent.Add(stored);
        host.Active.Add(stored with { RemoteAddresses = ranges });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Theory]
    [InlineData("198.51.100.0/255.255.0.0")]
    [InlineData("198.51.100.0/255.0.255.0")]
    [InlineData("198.51.100.0/0.0.0.255")]
    [InlineData("198.51.100.0/99")]
    [InlineData("198.51.100.0/ffff:ff00::")]
    [InlineData("LocalSubnet")]
    public async Task Another_range_is_replaced_by_the_declared_ones(string returned)
    {
        // Arrange
        var host = new HyperVScenario().With(HyperVScenario.Stored with { RemoteAddresses = [returned, "2001:db8:1::/48"] });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe([$"change the rule example-web for TCP 8443 at 198.51.100.7 from 198.51.100.0/24, 2001:db8:1::/48; now it is at 198.51.100.7 from {returned}, 2001:db8:1::/48"]);
    }

    [Fact]
    public async Task A_network_that_is_added_later_reaches_the_rule()
    {
        // Arrange
        var host = new HyperVScenario { Ranges = [.. HyperVScenario.Declaration.RemoteAddresses, "192.0.2.0/24"] }.With(HyperVScenario.Stored);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Active[0].RemoteAddresses.ShouldBe(["198.51.100.0/24", "2001:db8:1::/48", "192.0.2.0/24"]);
    }

    [Fact]
    public async Task Without_an_address_command_a_rule_holds_for_every_address_of_the_host()
    {
        // Arrange
        HyperVScenario host = new() { AddressCommand = [], Reported = "not used", Assigned = [] };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(["create the rule example-web for TCP 8443 at Any from 198.51.100.0/24, 2001:db8:1::/48"]);
        host.Writes.ShouldBe(["create example-web Any"]);
        host.Runner.Runs.ShouldNotContain(static run => run.FileName == HyperVScenario.AddressProgram);
    }

    [Fact]
    public async Task A_rule_for_one_address_is_widened_when_the_address_command_is_removed()
    {
        // Arrange
        var host = new HyperVScenario { AddressCommand = [] }.With(HyperVScenario.Stored);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(
            ["change the rule example-web for TCP 8443 at Any from 198.51.100.0/24, 2001:db8:1::/48; now it is at 198.51.100.7 from 198.51.100.0/24, 2001:db8:1::/48"]);
        host.Writes.ShouldBe(["change example-web Any"]);
    }

    [Theory]
    [InlineData]
    [InlineData("*")]
    [InlineData("Any")]
    public async Task Without_an_address_command_every_form_of_any_address_is_current(params string[] returned)
    {
        // Arrange
        HyperVScenario host = new() { AddressCommand = [] };
        host.Persistent.Add(HyperVScenario.Stored with { LocalAddresses = returned });
        host.Active.Add(HyperVScenario.Stored with { LocalAddresses = ["Any"] });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Empty);
    }

    [Fact]
    public async Task A_missing_rule_is_created_for_the_current_address()
    {
        // Arrange
        HyperVScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(["create the rule example-web for TCP 8443 at 198.51.100.7 from 198.51.100.0/24, 2001:db8:1::/48"]);
        host.Writes.ShouldBe(["create example-web 198.51.100.7"]);
    }

    [Fact]
    public async Task A_rule_with_an_accepted_name_and_no_scope_is_taken_over()
    {
        // Arrange
        var host = new HyperVScenario().With(HyperVScenario.Stored with { DisplayName = "Old example web", LocalAddresses = [], RemoteAddresses = ["Any"] });

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(
            ["change the rule example-web for TCP 8443 at 198.51.100.7 from 198.51.100.0/24, 2001:db8:1::/48; now it is at Any from Any, named Old example web"]);
        host.Writes.ShouldBe(["change example-web 198.51.100.7"]);
    }

    [Fact]
    public async Task A_rule_for_an_earlier_address_gets_the_current_one()
    {
        // Arrange
        var host = new HyperVScenario().With(HyperVScenario.Stored with { LocalAddresses = ["198.51.100.9"] });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["change the rule example-web for TCP 8443 at 198.51.100.7 from 198.51.100.0/24, 2001:db8:1::/48; now it is at 198.51.100.9 from 198.51.100.0/24, 2001:db8:1::/48"]);
        host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("port")]
    [InlineData("action")]
    [InlineData("creator")]
    [InlineData("policy")]
    [InlineData("enforcement")]
    [InlineData("priority")]
    [InlineData("scope")]
    [InlineData("display")]
    public async Task A_rule_that_is_not_the_declared_one_blocks_the_step(string difference)
    {
        // Arrange
        var stored = HyperVScenario.Stored;
        var host = new HyperVScenario().With(difference switch
        {
            "port" => stored with { LocalPorts = ["9443"] },
            "action" => stored with { Action = "Block" },
            "creator" => stored with { VmCreatorId = Guid.Empty.ToString("B") },
            "policy" => stored with { Source = "GroupPolicy" },
            "enforcement" => stored with { Status = "Inactive" },
            "priority" => stored with { Priority = 1 },
            "scope" => stored with { DisplayName = "Old example web", RemoteAddresses = ["203.0.113.0/24"] },
            _ => stored with { DisplayName = "Someone else" },
        });

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain("Resolve it before an apply.", StringComparison.Ordinal);
        host.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rule_in_only_one_store_blocks_the_step()
    {
        // Arrange
        HyperVScenario host = new();
        host.Persistent.Add(HyperVScenario.Stored);

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldContain("in only one policy store", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_rules_with_the_same_name_block_the_step()
    {
        // Arrange
        var host = new HyperVScenario().With(HyperVScenario.Stored).With(HyperVScenario.Stored with { Name = "EXAMPLE-WEB" });

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("More than one Hyper-V firewall rule is named example-web.");
    }

    [Fact]
    public async Task An_address_that_changes_during_the_apply_stops_the_write()
    {
        // Arrange
        HyperVScenario host = new();
        host.AfterRead = () =>
        {
            host.Reported = "198.51.100.8\n";
            host.Assigned = ["198.51.100.8"];
        };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: The addresses of the host changed. Plan again before an apply.");
        host.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "printed no address")]
    [InlineData("203.0.113.5\n", "must print only addresses in the declared ranges")]
    [InlineData("198.51.100.99\n", "must print only addresses in the declared ranges")]
    [InlineData("198.51.100.7\nnot an address\n", "must print only addresses in the declared ranges")]
    public async Task An_address_that_cannot_be_confirmed_blocks_the_step(string reported, string message)
    {
        // Arrange
        HyperVScenario host = new() { Reported = reported };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_distribution_that_is_not_registered_blocks_the_step()
    {
        // Arrange
        HyperVScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step("Missing"));

        // Assert
        observation.Reason.ShouldBe("The WSL distribution Missing is not registered for this account.");
    }

    [Theory]
    [InlineData("198.51.100.0", "8443", AbsoluteProgram, "remoteAddresses[0] must be")]
    [InlineData("198.51.100.0/24", "8010-8000", AbsoluteProgram, "rules[0].port must be")]
    [InlineData("198.51.100.0/24", "8443", "overlay.exe", "localAddressCommand must be")]
    public void An_invalid_declaration_is_refused(string range, string port, string program, string message)
    {
        // Arrange
        HyperVFirewallDeclaration declaration = new(Guid.NewGuid(), [range], [new HyperVFirewallRule("example-web", "Example web", "TCP", port)], [program]);
        Action create = () => _ = new HyperVFirewallStep(declaration, "Example", ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    private const string AbsoluteProgram = HyperVScenario.AddressProgram;
}
