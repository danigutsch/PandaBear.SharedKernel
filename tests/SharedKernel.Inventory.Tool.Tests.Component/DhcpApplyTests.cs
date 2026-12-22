namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the cutover gate, one-at-a-time reservation changes, no deletion of undeclared reservations and the independent readback of <c>apply</c>.</summary>
public sealed class DhcpApplyTests
{
    [Fact]
    public async Task Without_the_cutover_gate_apply_is_refused_before_any_credential_or_request_and_nothing_is_created()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace("cutover: true", "cutover: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("cutover: false");
        fixture.ShouldNotHaveBeenContacted();
        fixture.Server.Present.ShouldBeFalse();
    }

    [Fact]
    public async Task A_server_that_cannot_receive_client_broadcasts_is_refused_before_any_credential_or_request()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace("hostNetwork: true", "hostNetwork: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("67/udp");
        fixture.ShouldNotHaveBeenContacted();
    }

    [Fact]
    public async Task A_published_port_is_enough_to_pass_the_gate()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace("hostNetwork: true", "hostNetwork: false", StringComparison.Ordinal)
            .Replace("publishedUdp67: false", "publishedUdp67: true", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
    }

    [Fact]
    public async Task Apply_creates_the_scope_then_adds_each_reservation_on_its_own_and_reads_it_back()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.ActionList("actions").ShouldBe(["create_scope", "add_reservation:00:11:22:33:44:56", "add_reservation:00:11:22:33:44:58"]);
        fixture.Server.Present.ShouldBeTrue();
        fixture.Server.Enabled.ShouldBeTrue();
        fixture.Server.Leases.Select(lease => lease.Ip).ShouldBe(["192.0.2.10", "192.0.2.11"]);
        var set = fixture.Server.Requests.Where(request => request.Path == "dhcp/scopes/set").ShouldHaveSingleItem();
        set.Form.ContainsKey("reservedLeases").ShouldBeFalse();
        set.Form["useThisDnsServer"].ShouldBe("false");
        set.Form["dnsServers"].ShouldBe("192.0.2.53,192.0.2.54");
        fixture.Server.Requests.Count(request => request.Path == "dhcp/scopes/addReservedLease").ShouldBe(2);
        fixture.Server.Requests.Count(request => request.Path == "dhcp/scopes/get").ShouldBe(1);
        result.Report!["ok"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task A_second_apply_changes_nothing()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.ActionList("actions").ShouldBeEmpty();
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task Adding_one_declared_reservation_sends_exactly_one_add_and_nothing_else()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases.RemoveAt(1);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.ActionList("actions").ShouldBe(["add_reservation:00:11:22:33:44:58"]);
        fixture.Server.Writes.ShouldBe(["user/login", "dhcp/scopes/addReservedLease"]);
        fixture.Server.Leases.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_reservation_removed_from_the_declaration_stays_on_the_server_and_is_reported()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        var declaration = DhcpFixture.Declaration.Replace("""    - {mac: "00:11:22:33:44:58", ip: 192.0.2.11}""", "", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.Macs("unmanaged_reservations").ShouldBe(["00:11:22:33:44:58"]);
        fixture.Server.Leases.Count.ShouldBe(2);
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task A_changed_reservation_address_is_one_remove_and_one_add_for_that_hardware_address_only()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases[0] = fixture.Server.Leases[0] with { Ip = "192.0.2.12" };

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.ActionList("actions").ShouldBe(["replace_reservation:00:11:22:33:44:56"]);
        fixture.Server.Writes.ShouldBe(["user/login", "dhcp/scopes/removeReservedLease", "dhcp/scopes/addReservedLease"]);
        fixture.Server.Requests.Where(request => request.Path == "dhcp/scopes/removeReservedLease").ShouldHaveSingleItem().Form["hardwareAddress"].ShouldBe("00:11:22:33:44:56");
        fixture.Server.Leases.Where(lease => lease.Mac == "00-11-22-33-44-56").ShouldHaveSingleItem().Ip.ShouldBe("192.0.2.10");
    }

    [Fact]
    public async Task A_changed_scope_field_updates_the_scope_and_keeps_every_reservation()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Fields["routerAddress"] = "192.0.2.254";

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.ActionList("actions").ShouldBe(["update_scope"]);
        result.Report!["actions"]![0]!["fields"]!.AsArray().ShouldHaveSingleItem()!.GetValue<string>().ShouldBe("routerAddress");
        fixture.Server.Leases.Count.ShouldBe(2);
        fixture.Server.Fields["routerAddress"].ShouldBe("192.0.2.1");
        fixture.Server.Writes.ShouldBe(["user/login", "dhcp/scopes/set"]);
    }

    [Fact]
    public async Task An_add_that_the_server_acknowledges_but_does_not_keep_fails_the_readback()
    {
        // Arrange
        using var fixture = DhcpFixture.Converged();
        fixture.Server.Leases.RemoveAt(1);
        fixture.Server.IgnoreAdd = true;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!["ok"]!.GetValue<bool>().ShouldBeFalse();
        result.Report!.Macs("missing_reservations").ShouldBe(["00:11:22:33:44:58"]);
    }

    [Fact]
    public async Task A_refused_write_fails_the_run()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        fixture.Server.Overrides["dhcp/scopes/set"] = (System.Net.HttpStatusCode.OK, """{"status":"error","errorMessage":"private native text"}""");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldNotContain("private native text", StringComparison.Ordinal);
        fixture.Server.Present.ShouldBeFalse();
    }
}
