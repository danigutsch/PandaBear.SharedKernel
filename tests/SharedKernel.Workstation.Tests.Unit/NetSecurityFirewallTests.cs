using System.Text.Json;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the request to Windows PowerShell and how its output is read.</summary>
[Trait(TestTraitNames.CapabilityName, "HyperVFirewall")]
public sealed class NetSecurityFirewallTests
{
    private const string RequestVariable = "SHAREDKERNEL_WORKSTATION_HYPERV_REQUEST";

    [Fact]
    public async Task A_write_passes_the_rule_as_data_and_never_in_the_script()
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        NetSecurityFirewall firewall = new(HyperVScenario.Declaration, runner);

        // Act
        await firewall.Write(HyperVScenario.Rule, ["198.51.100.7"], create: true, TestContext.Current.CancellationToken);

        // Assert
        var run = runner.Runs.ShouldHaveSingleItem();
        run.Arguments.Take(3).ShouldBe(["-NoProfile", "-NonInteractive", "-Command"]);
        run.Arguments[3].ShouldNotContain("example-web", StringComparison.Ordinal);
        using var request = JsonDocument.Parse(run.StartInfo.Environment[RequestVariable]!);
        request.RootElement.GetProperty("Operation").GetString().ShouldBe("Create");
        request.RootElement.GetProperty("Creator").GetString().ShouldBe("{aaaaaaaa-1111-2222-3333-444444444444}");
        request.RootElement.GetProperty("LocalAddresses").EnumerateArray().Select(static item => item.GetString()).ShouldBe(["198.51.100.7"]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"Name":"example-web"}""")]
    [InlineData("""[{"Name":"example-web"}]""")]
    [InlineData("""[{"Name":"a","Name":"b"}]""")]
    [InlineData("""
        [{"Name":"a","DisplayName":"A","VMCreatorId":"","Protocol":"TCP","LocalPorts":"1","Direction":"1","Action":"2","Enabled":"1","RulePriority":2,
          "Profiles":"Any","LocalAddresses":{"value":["198.51.100.7"],"Count":1},"RemoteAddresses":null,"RemotePorts":null,"PolicyStoreSourceType":"1","EnforcementStatus":"1"}]
        """)]
    public async Task An_output_that_is_not_a_list_of_rules_is_an_error(string output)
    {
        // Arrange
        NetSecurityFirewall firewall = new(HyperVScenario.Declaration, ScriptedProcessRunner.Returning(new ProcessOutput(0, output)));
        Func<Task> read = async () => await firewall.Read("ActiveStore", TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The NetSecurity module printed Hyper-V firewall rules of the ActiveStore that are not understood.");
    }

    [PowerShellFact]
    public async Task PowerShell_reads_only_the_declared_rules_through_the_bridge()
    {
        // Arrange
        using FakeNetSecurityModule module = new();

        // Act
        var rules = await module.Firewall.Read("PersistentStore", TestContext.Current.CancellationToken);

        // Assert
        var rule = rules.ShouldHaveSingleItem();
        rule.Name.ShouldBe("example-web");
        rule.DisplayName.ShouldBe("PersistentStore");
        rule.Direction.ShouldBe("Monday");
        rule.LocalAddresses.ShouldBe(["198.51.100.7"]);
        rule.RemoteAddresses.ShouldBe(["198.51.100.0/24", "2001:db8:1::/48"]);
        rule.RemotePorts.ShouldBeEmpty();
    }

    [PowerShellFact]
    public async Task PowerShell_creates_a_rule_with_every_declared_value()
    {
        // Arrange
        using FakeNetSecurityModule module = new();

        // Act
        await module.Firewall.Write(HyperVScenario.Rule, ["198.51.100.7", "2001:db8:1::7"], create: true, TestContext.Current.CancellationToken);

        // Assert
        module.Written.ShouldBe("example-web|Example web|{aaaaaaaa-1111-2222-3333-444444444444}|2|8443|198.51.100.7,2001:db8:1::7|198.51.100.0/24,2001:db8:1::/48");
    }

    [PowerShellFact]
    public async Task PowerShell_gives_an_existing_rule_the_declared_name_and_scope()
    {
        // Arrange
        using FakeNetSecurityModule module = new();

        // Act
        await module.Firewall.Write(HyperVScenario.Rule, ["Any"], create: false, TestContext.Current.CancellationToken);

        // Assert
        module.Written.ShouldBe("example-web|Example web|Any|198.51.100.0/24,2001:db8:1::/48");
    }
}
