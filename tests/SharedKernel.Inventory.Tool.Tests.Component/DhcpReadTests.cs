using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that <c>plan</c> and <c>verify</c> only read, report by name, and fail on drift or on a scope that exists before the cutover.</summary>
public sealed class DhcpReadTests
{
    [Fact]
    public async Task Plan_of_an_empty_server_names_the_scope_and_each_reservation_and_sends_no_write()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["ok"]!.GetValue<bool>().ShouldBeFalse();
        result.Report!.ActionList("planned_actions").ShouldBe(["create_scope", "add_reservation:00:11:22:33:44:56", "add_reservation:00:11:22:33:44:58"]);
        fixture.Server.Writes.ShouldBe(["user/login"]);
        fixture.Server.Requests.Select(request => request.Path).ShouldBe(["user/login", "dhcp/scopes/list", "user/logout"]);
    }

    [Fact]
    public async Task Plan_and_verify_of_a_converged_server_are_empty_and_successful()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();

        var plan = await fixture.Run("plan");
        plan.ShouldNotLeakSecrets();

        // Act
        var verify = await fixture.Run("verify");

        // Assert
        verify.ShouldNotLeakSecrets();
        plan.Exit.ShouldBe(0);
        verify.Exit.ShouldBe(0, verify.Error);
        plan.Report!.ActionList("planned_actions").ShouldBeEmpty();
        plan.Report!["scope"]!["enabled_as_reported"]!.GetValue<bool>().ShouldBeTrue();
        plan.Report!.Macs("matching_reservations").ShouldBe(["00:11:22:33:44:56", "00:11:22:33:44:58"]);
        fixture.Server.Writes.ShouldBe(["user/login", "user/login"]);
    }

    [Fact]
    public async Task Verify_fails_on_a_missing_server_scope()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!["problems"]!.AsArray().ShouldHaveSingleItem();
        result.Report!.Macs("missing_reservations").Length.ShouldBe(2);
    }

    [Fact]
    public async Task One_missing_reservation_plans_exactly_one_action()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases.RemoveAt(1);

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Report!.ActionList("planned_actions").ShouldBe(["add_reservation:00:11:22:33:44:58"]);
        result.Report!["changes"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task Verify_names_scope_field_drift_and_reservation_drift()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Fields["routerAddress"] = "192.0.2.254";
        fixture.Server.Fields["useThisDnsServer"] = "true";
        fixture.Server.Fields["dnsServers"] = "192.0.2.54,192.0.2.53";
        fixture.Server.Leases[0] = fixture.Server.Leases[0] with { Ip = "192.0.2.12", HostName = "scanner" };

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.DifferenceFields("scope_differences").ShouldBe(["routerAddress", "useThisDnsServer", "dnsServers"]);
        var drift = result.Report!["drifted_reservations"]!.AsArray().ShouldHaveSingleItem()!;
        drift["mac"]!.GetValue<string>().ShouldBe("00:11:22:33:44:56");
        drift.AsObject().DifferenceFields("differences").ShouldBe(["ip", "hostName"]);
    }

    [Fact]
    public async Task An_undeclared_reservation_is_reported_and_does_not_fail_verification()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases.Add(new("00-11-22-33-44-60", "192.0.2.20", "guest", null));

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.Macs("unmanaged_reservations").ShouldBe(["00:11:22:33:44:60"]);
        result.Report!["changes"]!.GetValue<int>().ShouldBe(0);
    }

    [Fact]
    public async Task Before_the_cutover_an_absent_scope_verifies_and_no_scope_is_requested()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace("cutover: true", "cutover: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["state"]!.GetValue<string>().ShouldBe("pre-cutover");
        fixture.Server.Requests.Select(request => request.Path).ShouldBe(["user/login", "dhcp/scopes/list", "user/logout"]);
    }

    [Fact]
    public async Task Before_the_cutover_a_scope_that_already_exists_fails_verification_but_plan_still_reads()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        var declaration = DhcpFixture.Declaration.Replace("cutover: true", "cutover: false", StringComparison.Ordinal);

        var verify = await fixture.Run("verify", declaration);
        verify.ShouldNotLeakSecrets();

        // Act
        var plan = await fixture.Run("plan", declaration);

        // Assert
        plan.ShouldNotLeakSecrets();
        verify.Exit.ShouldBe(1);
        verify.Report!["problems"]!.AsArray().ShouldHaveSingleItem();
        plan.Exit.ShouldBe(0);
        plan.Report!.ActionList("planned_actions").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cutover_declaration_whose_server_cannot_receive_broadcasts_fails_verification()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        var declaration = DhcpFixture.Declaration.Replace("hostNetwork: true", "hostNetwork: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!["problems"]!.AsArray().ShouldHaveSingleItem()!.GetValue<string>().ShouldContain("67/udp", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Spelling_of_the_hardware_address_and_empty_optional_text_do_not_cause_drift()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases[0] = new("00-11-22-33-44-56".ToUpperInvariant(), "192.0.2.10", "printer", "office");
        fixture.Server.Leases[1] = new("00-11-22-33-44-58", "192.0.2.11", "", "");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
    }

    [Fact]
    public async Task A_wrong_or_missing_credential_changes_nothing_and_the_retry_succeeds()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        var missing = await fixture.Run("apply", password: null);
        missing.ShouldNotLeakSecrets();
        var wrong = await fixture.Run("apply", password: "wrong-value");
        wrong.ShouldNotLeakSecrets();

        // Act
        var retried = await fixture.Run("apply");

        // Assert
        retried.ShouldNotLeakSecrets();
        missing.Exit.ShouldBe(2);
        wrong.Exit.ShouldBe(2);
        retried.Exit.ShouldBe(0, retried.Error);
        fixture.Server.Requests.Where(request => request.Path == "dhcp/scopes/set").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_transport_fault_is_reported_without_native_text()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        fixture.Server.Faults.Add("dhcp/scopes/list");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldNotContain("private transport failure", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"status":"ok","response":{}}""", "dhcp/scopes/list")]
    [InlineData("""{"status":"ok","response":{"scopes":[1]}}""", "dhcp/scopes/list")]
    [InlineData("""{"status":"ok","response":{"scopes":[{"name":"lan"}]}}""", "dhcp/scopes/list")]
    [InlineData("""{"status":"ok","response":{"scopes":[{"name":"lan","enabled":true}]}}""", "dhcp/scopes/get")]
    [InlineData("""{"status":"ok","response":{"startingAddress":"192.0.2.100","endingAddress":"x","subnetMask":"255.255.255.0","routerAddress":"192.0.2.1","dnsUpdates":false,"leaseTimeDays":1,"useThisDnsServer":false,"allowOnlyReservedLeases":false}}""", "dhcp/scopes/get")]
    [InlineData("""{"status":"error"}""", "dhcp/scopes/get")]
    public async Task An_incomplete_native_answer_fails_without_a_verdict(string body, string path)
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Overrides[path] = (HttpStatusCode.OK, body);
        if (path == "dhcp/scopes/get")
        {
            fixture.Server.Overrides["dhcp/scopes/list"] = (HttpStatusCode.OK, """{"status":"ok","response":{"scopes":[{"name":"lan","enabled":true}]}}""");
        }

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Report!.ShouldBeNull();
    }

    [Theory]
    [InlineData("""[1]""")]
    [InlineData("""[{"hardwareAddress":"zz","address":"192.0.2.10"}]""")]
    [InlineData("""[{"hardwareAddress":"00-11-22-33-44-56","address":"fe80::1"}]""")]
    [InlineData("""{"not":"a list"}""")]
    public async Task A_malformed_reservation_list_fails_without_a_verdict(string leases)
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.LeaseNode = System.Text.Json.Nodes.JsonNode.Parse(leases);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Report!.ShouldBeNull();
    }
}
