using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how blocking operations treat sparse native data, transport faults and unusual declared values.</summary>
public sealed class AdblockEdgeTests
{
    [Theory]
    [InlineData("settings/get")]
    [InlineData("dnsClient/resolve")]
    [InlineData("allowed/list")]
    public async Task A_transport_fault_fails_closed_and_still_closes_the_session(string path)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Faults.Add(path);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldNotContain("private transport", StringComparison.Ordinal);
        fixture.Server.Requests[^1].Path.ShouldBe("user/logout");
    }

    [Fact]
    public async Task Sparse_answers_are_read_as_not_resolving()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Overrides["dnsClient/resolve"] = (HttpStatusCode.OK,
            """{"status":"ok","response":{"result":{"Answer":[null,{"Type":"A"},{"RDATA":{"IPAddress":""}}]}}}""");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Proof("failed_fqdns").ShouldBe(["media.example.test", "shop.example.test"]);
    }

    [Fact]
    public async Task Blank_child_names_and_a_missing_landed_domain_are_skipped()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["allowed/list"] = (HttpStatusCode.OK, """{"status":"ok","response":{"zones":["a.test",".",""],"records":[]}}""");

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        result.Report!.Values("allow_fqdns", "unmanaged").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_zone_walk_that_never_ends_is_refused()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Endless = true;
        using var http = new HttpClient(fixture.Server.Transport) { BaseAddress = new Uri("http://dns-admin.example.test:5380") };
        var session = new TechnitiumApi(http);
        await session.Login("admin", FakeTechnitium.AdminPassword, TestContext.Current.CancellationToken);
        var api = new AdblockApi(session, 50);

        Func<Task> walk = async () => await api.Read(TestContext.Current.CancellationToken);

        // Act
        var failure = await walk.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldContain("Incomplete", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unparseable_live_URL_is_reported_without_its_text()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Urls.Add("::private-not-a-url::");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!["drift"]!.AsArray().ShouldHaveSingleItem()!["values"]!.AsArray().ShouldHaveSingleItem()!.GetValue<string>().ShouldBe("<unparseable url>");
    }

    [Fact]
    public async Task An_administrator_name_over_255_characters_is_rejected()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        var data = AdblockFixture.Declaration.Replace("username: admin", "username: " + new string('a', 256), StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("plan", data);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_server_that_reports_no_blocking_type_is_not_a_type_mismatch()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Type = "";

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Report!.Drift().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("probe: ads.example.test", "probe: ads_1-x.example.test")]
    [InlineData("passwordRef: TECHNITIUM_TEST_PASSWORD", "passwordRef: _UNDERSCORE_REF_1")]
    [InlineData("bypass: [192.0.2.99]", "bypass: [192.0.2.0/24, '2001:db8::/32']")]
    [InlineData("endpoint: http://dns-admin.example.test:5380", "endpoint: https://dns-admin.example.test")]
    public async Task Unusual_but_valid_values_are_accepted(string source, string valid)
    {
        // Arrange
        using var fixture = new AdblockFixture();
        var data = AdblockFixture.Declaration.Replace(source, valid, StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("plan", data);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
    }
}
