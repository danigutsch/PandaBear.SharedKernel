using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the operator reads optional declaration fields and incomplete native scope details.</summary>
public sealed class DhcpShapeTests
{
    [Theory]
    [InlineData("startingAddress")]
    [InlineData("endingAddress")]
    [InlineData("subnetMask")]
    [InlineData("routerAddress")]
    [InlineData("dnsUpdates")]
    [InlineData("leaseTimeDays")]
    [InlineData("useThisDnsServer")]
    [InlineData("allowOnlyReservedLeases")]
    public async Task A_scope_detail_without_a_required_field_fails_without_a_verdict(string field)
    {
        using var fixture = new DhcpFixture();
        fixture.Server.Converge();
        fixture.Server.Patches[field] = null;

        var result = await fixture.Run("verify");

        result.Exit.ShouldBe(1);
        result.Report.ShouldBeNull();
    }

    [Theory]
    [InlineData("dnsServers", "\"x\"")]
    [InlineData("dnsServers", """["not-an-address"]""")]
    [InlineData("reservedLeases", """3""")]
    [InlineData("domainName", """5""")]
    public async Task A_scope_detail_with_a_field_of_the_wrong_shape_fails_without_a_verdict(string field, string value)
    {
        using var fixture = new DhcpFixture();
        fixture.Server.Converge();
        fixture.Server.Patches[field] = JsonNode.Parse(value);

        var result = await fixture.Run("verify");

        result.Exit.ShouldBe(1);
        result.Report.ShouldBeNull();
    }

    [Theory]
    [InlineData("dnsServers", "dnsServers")]
    [InlineData("domainName", "domainName")]
    public async Task A_scope_detail_that_omits_an_optional_field_reports_it_as_a_difference(string field, string reported)
    {
        using var fixture = new DhcpFixture();
        fixture.Server.Converge();
        fixture.Server.Patches[field] = null;

        var result = await fixture.Run("verify");

        result.Exit.ShouldBe(1);
        result.Report!.DifferenceFields("scope_differences").ShouldBe([reported]);
    }

    [Fact]
    public async Task A_scope_detail_without_a_reservation_list_has_no_reservations()
    {
        using var fixture = new DhcpFixture();
        fixture.Server.Converge();
        fixture.Server.Patches["reservedLeases"] = null;

        var result = await fixture.Run("plan");

        result.Report!.ActionList("planned_actions").ShouldBe(["add_reservation:00:11:22:33:44:56", "add_reservation:00:11:22:33:44:58"]);
    }

    [Fact]
    public async Task Optional_fields_default_and_may_be_set_explicitly()
    {
        using var fixture = new DhcpFixture();
        var minimal = DhcpFixture.Declaration[..DhcpFixture.Declaration.IndexOf("  leaseTimeDays", StringComparison.Ordinal)];

        var defaults = await fixture.Run("apply", minimal);
        var set = fixture.Server.Requests.Where(request => request.Path == "dhcp/scopes/set").ShouldHaveSingleItem();

        defaults.Exit.ShouldBe(0, defaults.Error);
        set.Form["leaseTimeDays"].ShouldBe("1");
        set.Form["dnsUpdates"].ShouldBe("false");
        set.Form["allowOnlyReservedLeases"].ShouldBe("false");
        fixture.Server.Leases.ShouldBeEmpty();

        var explicitly = minimal + "  dnsUpdates: true\n  allowOnlyReservedLeases: true\n  leaseTimeDays: 7\n";
        var changed = await fixture.Run("apply", explicitly);

        changed.Exit.ShouldBe(0, changed.Error);
        changed.Report!["actions"]![0]!["fields"]!.AsArray().Select(item => (string)item!).ShouldBe(["dnsUpdates", "leaseTimeDays", "allowOnlyReservedLeases"]);
        fixture.Server.Fields["leaseTimeDays"].ShouldBe("7");
    }

    [Theory]
    [InlineData("  name: lan", "  name: ", "name")]
    [InlineData("  routerAddress: 192.0.2.1", "  routerAddress: fe80::1", "ipv6")]
    [InlineData("  routerAddress: 192.0.2.1", "  routerAddress: 300.0.2.1", "range")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "zz:11:22:33:44:56", ip: 192.0.2.10}""", "hex")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:56", ip: "fe80::1"}""", "ipv6 reservation")]
    public async Task Further_unusable_values_are_refused(string original, string replacement, string reason)
    {
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal);
        declaration.ShouldNotBe(DhcpFixture.Declaration, reason);

        var result = await fixture.Run("summary", declaration);

        result.Exit.ShouldBe(1);
    }

    [Fact]
    public async Task An_overlong_host_name_or_comment_is_refused()
    {
        using var fixture = new DhcpFixture();
        var declaration = DhcpFixture.Declaration.Replace("hostName: printer", "hostName: " + new string('h', 256), StringComparison.Ordinal);

        var result = await fixture.Run("summary", declaration);

        result.Exit.ShouldBe(1);
    }
}
