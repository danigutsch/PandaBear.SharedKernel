namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every Technitium command that does not administer users refuses an account with Administration rights before any request that reads or changes state.</summary>
public sealed class TechnitiumPrivilegeRefusalTests
{
    private const string Refusal = "Refused before any change: DNS account 'admin' holds Administration permission (View, Modify, Delete). "
        + "This command never needs it. Sign in with a dedicated account that has no Administration permission.";

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Adblock_refuses_an_account_with_administration_before_any_other_request(string verb)
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Administration = (true, true, true);

        // Act
        var result = await fixture.Run(verb);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.TrimEnd().ShouldBe(Refusal);
        result.Error.ShouldNotContain(FakeTechnitium.AdminPassword, StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeTechnitium.Session, StringComparison.Ordinal);
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Dhcp_refuses_an_account_with_administration_before_any_other_request(string verb)
    {
        // Arrange
        using var fixture = new DhcpFixture();
        fixture.Server.Administration = (true, true, true);

        // Act
        var result = await fixture.Run(verb);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.TrimEnd().ShouldBe(Refusal);
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    [Fact]
    public async Task Dns_recovery_refuses_an_account_with_administration_before_any_other_request()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Administration = (true, true, true);

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.TrimEnd().ShouldBe(Refusal);
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    [Theory]
    [InlineData(true, false, false, "View")]
    [InlineData(false, true, false, "Modify")]
    [InlineData(false, false, true, "Delete")]
    public async Task Any_single_administration_right_is_enough_to_refuse(bool view, bool modify, bool delete, string right)
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Administration = (view, modify, delete);

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("permission (" + right + ").", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_login_that_does_not_report_permissions_is_refused()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["user/login"] = (System.Net.HttpStatusCode.OK, """{"status":"ok","token":"t"}""");

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.TrimEnd().ShouldBe("Refused before any change: the DNS server did not report the permissions of account 'admin', so it cannot be shown to hold no Administration permission.");
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    [Theory]
    [InlineData("""{"status":"ok","token":"t","info":{"permissions":{"Administration":{"canView":false,"canModify":false}}}}""")]
    [InlineData("""{"status":"ok","token":"t","info":{"permissions":{"Administration":{"canView":"no","canModify":false,"canDelete":false}}}}""")]
    public async Task A_login_with_an_incomplete_administration_section_is_refused(string body)
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["user/login"] = (System.Net.HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("did not report the permissions", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dns_records_refuses_an_account_with_administration_before_reading_a_zone()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Api.EnqueueJson(System.Net.HttpStatusCode.OK, TechnitiumLogin.Json("disposable-session", (true, true, true)));
        f.Api.EnqueueJson(System.Net.HttpStatusCode.OK, """{"status":"ok"}""");

        // Act
        var (exit, report, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.TrimEnd().ShouldBe(Refusal.Replace("'admin'", "'service'", StringComparison.Ordinal));
        error.ShouldNotContain("disposable-pass", StringComparison.Ordinal);
        error.ShouldNotContain("disposable-session", StringComparison.Ordinal);
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldBe(["/api/user/login", "/api/user/logout"]);
    }

    [Fact]
    public async Task Dns_transfer_refuses_a_primary_account_with_administration_before_the_secondary_signs_in()
    {
        // Arrange
        using var f = new DnsTransferFlowFixture();
        f.LoginWithAdministration();

        // Act
        var (exit, report, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.TrimEnd().ShouldBe(Refusal.Replace("'admin'", "'primary-service'", StringComparison.Ordinal).Replace("(View, Modify, Delete)", "(View)", StringComparison.Ordinal));
        error.ShouldNotContain("first-session", StringComparison.Ordinal);
        f.PrimaryRequests.ShouldBe(["/api/user/login", "/api/user/logout"]);
    }

    [Fact]
    public async Task Sign_in_names_the_account_and_asks_the_server_to_report_its_permissions()
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        var login = fixture.Server.Requests[0];
        login.Path.ShouldBe("user/login");
        login.Form.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Key + "=" + pair.Value)
            .ShouldBe(["includeInfo=true", "pass=" + FakeTechnitium.AdminPassword, "user=admin"]);
    }

    [Fact]
    public async Task A_login_without_a_session_stops_before_any_other_request()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["user/login"] = (System.Net.HttpStatusCode.OK, """{"status":"ok","info":{"permissions":{"Administration":{"canView":false,"canModify":false,"canDelete":false}}}}""");

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task The_metrics_token_login_asks_for_no_account_information()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint();

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Requests[0].Form.Keys.Order(StringComparer.Ordinal).ToList().ShouldBe(["includeInfo", "pass", "user"]);
    }

    [Fact]
    public async Task The_metrics_token_command_signs_in_as_an_administrator_without_inspecting_permissions()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Administration = (true, true, true);

        // Act
        var result = await fixture.Mint();

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Error.ShouldNotContain("Refused before any change", StringComparison.Ordinal);
    }
}
