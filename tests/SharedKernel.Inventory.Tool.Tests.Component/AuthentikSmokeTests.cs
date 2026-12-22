using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the Authentik smoke check passes a healthy site with the declared requests only, and fails each fault by name.</summary>
public sealed class AuthentikSmokeTests
{
    [Fact]
    public async Task A_healthy_site_passes_sends_only_the_declared_requests_and_leaves_no_session_or_token()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var line in new[] { "OK https://auth.test/-/health/live/ -> 204", "OK https://auth.test/-/health/ready/ -> 204", "OK https://auth.test/if/flow/default-authentication-flow/ -> 200",
            "OK https://app.test/ -> 302 to https://auth.test/ authorize", "OK https://auth.test/application/o/app-one/.well-known/openid-configuration issuer=https://auth.test/application/o/app-one/",
            "OK app-one authorize -> 302 to the login flow", "OK akadmin signed in with password; the session identifies it\nOK the session that this check opened was ended" })
        {
            result.Output.ShouldContain(line, StringComparison.Ordinal);
        }

        f.Methods.OrderBy(static method => method, StringComparer.Ordinal).ToArray().ShouldBe(["GET", "POST"]);
        f.Server.Requests.Where(static request => request.Method == "POST").Select(static request => request.Path.Split('?')[0]).Distinct().ShouldHaveSingleItem()
            .ShouldBe("/api/v3/flows/executor/default-authentication-flow/");
        f.Upstream.ShouldHaveSingleItem().ShouldBe(("GET", "/"));
        f.Server.Requests.Count(static request => request.Path.StartsWith("/if/flow/", StringComparison.Ordinal)).ShouldBe(1);
        f.Server.Sessions.ShouldBe(0);
        f.Server.TokensIssued.ShouldBe(0);
        f.SecretReads.ShouldBe(1);
    }

    [Fact]
    public async Task A_provider_that_is_down_fails_every_check_and_nothing_reads_as_healthy()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Down = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldNotContain("OK https://auth.test", StringComparison.Ordinal);
        foreach (var line in new[] { "FAIL https://auth.test/-/health/live/: no answer within the deadline", "FAIL https://auth.test/-/health/ready/: no answer", "UNPROVEN cannot resolve the default flow",
            "FAIL https://auth.test/application/o/app-one/.well-known/openid-configuration: discovery answered no answer", "UNPROVEN app-one authorize never answered" })
        {
            result.Output.ShouldContain(line, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NoContent)]
    public async Task Both_health_statuses_pass(HttpStatusCode status)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Health = status;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_redirect_or_an_ingress_error_is_not_healthy(HttpStatusCode status)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Health = status;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL https://auth.test/-/health/live/: HTTP", StringComparison.Ordinal);
        result.Output.ShouldContain("expected 200 or 204", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_client_ID_is_rejected_by_the_authorization_request_and_the_right_one_passes_again()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("clientId: client-one", "clientId: client-wrong", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL app-one authorize answered HTTP 400, not a redirect to the login flow: <html>Redirect URI Error</html>", StringComparison.Ordinal);
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(false, false, "answered HTTP 400, not a redirect")]
    [InlineData(true, false, "refused with invalid_request (bad client)")]
    [InlineData(false, true, "refused with invalid_request (bad client)")]
    public async Task A_redirect_URI_the_provider_does_not_allow_fails_whether_the_error_is_a_page_a_query_or_a_fragment(bool fragment, bool query, string reason)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.ErrorInFragment = fragment;
        f.Server.ErrorInQuery = query;

        // Act
        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("https://app.test/callback", "https://app.test/elsewhere", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL app-one authorize {reason}", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK app-one authorize", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_discovery_issuer_that_is_not_the_declared_one_fails_and_a_page_that_is_not_JSON_fails()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Issuer = "https://auth.test/application/o/other/";

        // Act
        var wrong = await f.Run();

        // Assert
        wrong.ShouldNotLeakSecrets();
        wrong.ExitCode.ShouldBe(1);
        wrong.Output.ShouldContain("issuer is 'https://auth.test/application/o/other/', not the declared 'https://auth.test/application/o/app-one/'", StringComparison.Ordinal);
        f.Server.Issuer = null;
        f.Server.DiscoveryIsHtml = true;
        var page = await f.Run();
        page.ShouldNotLeakSecrets();
        page.ExitCode.ShouldBe(1);
        page.Output.ShouldContain("the answer is not an OpenID discovery document", StringComparison.Ordinal);
        f.Server.DiscoveryIsHtml = false;
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_host_that_answers_an_anonymous_request_itself_fails_the_forward_authentication_check()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Unprotected = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL https://app.test/: an anonymous request got HTTP 200", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_cut_off_by_the_per_request_deadline()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Hang = true;

        // Act
        var result = await f.Run(timeout: "0.2");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("FAIL https://auth.test/-/health/live/: no answer within the deadline", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("99999999999")]
    public async Task An_unusable_timeout_is_refused_before_any_request(string timeout)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run(timeout: timeout);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Transports.ShouldBe(0);
        f.SecretReads.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_without_forward_authentication_or_a_break_glass_account_reads_no_credential_and_sends_no_post()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run("version: 1\nserver: https://auth.test\napplications:\n  - slug: app-one\n    clientId: client-one\n    redirectUri: https://app.test/callback\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.SecretReads.ShouldBe(0);
        f.Upstream.ShouldBeEmpty();
        f.Methods.ShouldHaveSingleItem().ShouldBe("GET");
    }
}
