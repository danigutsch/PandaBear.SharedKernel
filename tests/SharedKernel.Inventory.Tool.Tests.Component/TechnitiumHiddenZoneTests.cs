using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>
/// Proves that a declared zone the listing omits is created only when the server says it does not exist, because Technitium
/// omits a zone the account may not view: it answers that zone's read with "Access was denied." and an absent zone's read with
/// "No such zone was found for: ..." or, when an enclosing zone exists, with that zone's records under its own name, as a live v15 server did.
/// </summary>
public sealed class TechnitiumHiddenZoneTests
{
    private const string Hidden = "Refused before any change: DNS account 'service' may not view zone 'workshop.test' or the zone that encloses it, so the zone cannot be compared or created. "
        + "Grant the account View on that zone, or on the enclosing zone when the declared zone does not exist yet.";

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Dns_records_refuses_a_zone_the_account_may_not_view_instead_of_planning_to_create_it(string mode)
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.HiddenZone();
        f.Ok();

        // Act
        var (exit, report, error) = await f.Invoke(mode);

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.ShouldBe(Hidden + "\n");
        error.ShouldNotContain("disposable-pass", StringComparison.Ordinal);
        error.ShouldNotContain("disposable-session", StringComparison.Ordinal);
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldBe(["/api/user/login", "/api/zones/list", "/api/zones/records/get", "/api/user/logout"]);
    }

    [Fact]
    public async Task The_absence_probe_reads_exactly_the_declared_zone()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.HiddenZone();
        f.Ok();

        await f.Invoke("plan");

        // Act
        var probe = f.Api.Requests[2];

        // Assert
        probe.PathAndQuery.ShouldBe("/api/zones/records/get");
        probe.Body!.Split('&').Order(StringComparer.Ordinal).ToArray().ShouldBe(["domain=workshop.test", "listZone=true", "zone=workshop.test"]);
    }

    [Fact]
    public async Task Dns_records_plans_to_create_a_zone_the_server_says_does_not_exist()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones(null);
        f.Ok();

        // Act
        var (exit, report, error) = await f.Invoke("plan");

        // Assert
        exit.ShouldBe(0, error);
        report["plan"]!["missing_zones"]!.AsArray().Select(zone => (string?)zone!["zone"]).ShouldBe(["workshop.test"]);
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldBe(["/api/user/login", "/api/zones/list", "/api/zones/records/get", "/api/user/logout"]);
    }

    [Theory]
    [InlineData("""{"status":"ok","response":{"zone":{"name":"test"},"records":[]}}""")]
    [InlineData("""{"status":"ok","response":{"zone":{"name":"Test."},"records":[]}}""")]
    public async Task Dns_records_plans_to_create_a_zone_whose_read_is_answered_by_an_enclosing_zone(string answer)
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.UnlistedZoneAnswer(answer);
        f.Ok();

        // Act
        var (exit, report, error) = await f.Invoke("plan");

        // Assert
        exit.ShouldBe(0, error);
        report["plan"]!["missing_zones"]!.AsArray().Select(zone => (string?)zone!["zone"]).ShouldBe(["workshop.test"]);
    }

    [Theory]
    [InlineData("""{"status":"ok","response":{"records":[]}}""")]
    [InlineData("""{"status":"ok","response":{"zone":{"name":"workshop.test"},"records":[]}}""")]
    [InlineData("""{"status":"ok","response":{"zone":{"name":"Workshop.Test."},"records":[]}}""")]
    [InlineData("""{"status":"ok","response":{"zone":{"name":""},"records":[]}}""")]
    [InlineData("""{"status":"ok","response":{"zone":{},"records":[]}}""")]
    [InlineData("""{"status":"error","response":{"zone":{"name":"test"}}}""")]
    [InlineData("""{"status":"error","errorMessage":"Zone is disabled."}""")]
    [InlineData("""{"status":"error"}""")]
    [InlineData("""{"status":"invalid-token"}""")]
    [InlineData("""{"status":"error","errorMessage":"no such zone was found for: workshop.test"}""")]
    [InlineData("""{"status":"error","errorMessage":"Access was denied"}""")]
    [InlineData("""["status","error"]""")]
    public async Task Any_other_answer_about_an_unlisted_zone_fails_without_creating_it(string answer)
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.UnlistedZoneAnswer(answer);
        f.Ok();

        // Act
        var (exit, report, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.ShouldBe("DNS reconciliation failed. Check administration access, the native response and the independent DNS listener.\n");
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldNotContain("/api/zones/create");
    }

    [Fact]
    public async Task An_unreadable_answer_about_an_unlisted_zone_fails_without_creating_it()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Api.EnqueueJson(HttpStatusCode.OK, """{"status":"ok","response":{"zones":[]}}""");
        f.Api.EnqueueJson(HttpStatusCode.InternalServerError, """{"status":"error","errorMessage":"No such zone was found for: workshop.test"}""");
        f.Ok();

        // Act
        var (exit, _, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldNotContain("/api/zones/create");
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Dns_recovery_refuses_a_child_zone_the_account_may_not_view(string verb)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Add("vault.example.test");
        fixture.Server.Hidden.Add("vault.example.test");

        // Act
        var result = await fixture.Run(verb, ack: verb == "apply");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldBe("Refused before any change: DNS account 'admin' may not view zone 'vault.example.test' or the zone that encloses it, so the zone cannot be compared or created. "
            + "Grant the account View on that zone, or on the enclosing zone when the declared zone does not exist yet.\n");
        result.Error.ShouldNotContain(FakeTechnitium.AdminPassword, StringComparison.Ordinal);
        fixture.Server.Writes.Where(path => path != "user/login").ShouldBeEmpty();
        fixture.Server.Requests.Select(request => request.Path).ShouldContain("zones/records/get");
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Dns_recovery_refuses_an_absent_child_zone_whose_enclosing_zone_the_account_may_not_view(string verb)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Add("example.test");
        fixture.Server.Hidden.Add("example.test");

        // Act
        var result = await fixture.Run(verb, ack: verb == "apply");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldBe("Refused before any change: DNS account 'admin' may not view zone 'vault.example.test' or the zone that encloses it, so the zone cannot be compared or created. "
            + "Grant the account View on that zone, or on the enclosing zone when the declared zone does not exist yet.\n");
        result.Error.ShouldNotContain(FakeTechnitium.AdminPassword, StringComparison.Ordinal);
        fixture.Server.Writes.Where(path => path != "user/login").ShouldBeEmpty();
        fixture.Server.Requests.Select(request => request.Path).ShouldContain("zones/records/get");
    }

    [Fact]
    public async Task Dns_recovery_creates_an_absent_child_zone_under_a_visible_enclosing_zone()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Add("example.test");

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Requests.Where(request => request.Path == "zones/create").Select(request => request.Form["zone"]).ShouldBe(["vault.example.test"]);
    }

    [Fact]
    public async Task Dns_recovery_still_creates_a_child_zone_the_server_says_does_not_exist()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Requests.Count(request => request.Path == "zones/create").ShouldBe(1);
    }
}
