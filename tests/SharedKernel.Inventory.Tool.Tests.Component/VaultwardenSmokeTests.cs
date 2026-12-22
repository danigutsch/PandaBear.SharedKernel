namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the Vaultwarden smoke check passes a healthy vault with the declared requests only, and fails each fault by name without ever reporting an unproven check healthy.</summary>
public sealed class VaultwardenSmokeTests
{
    [Fact]
    public async Task A_healthy_vault_passes_and_only_the_registration_probe_is_a_post()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var line in new[] { "OK https://vault.test/alive -> 200", "OK https://vault.test/ answers X-Frame-Options: DENY", "OK /webauthn-connector.html is framable: the two-step prompt can load",
            "OK WebAuthn rp_id vault.test: the registered security keys still bind", "OK https://vault.test/identity/sso/prevalidate -> token issued (SSO on)", "OK self-registration refused",
            "OK https://auth.test/application/o/vaultwarden/.well-known/openid-configuration issuer=https://auth.test/application/o/vaultwarden/" })
        {
            result.Output.ShouldContain(line, StringComparison.Ordinal);
        }

        f.Vault.Requests.Where(static request => request.Method != "GET").ShouldHaveSingleItem().ShouldBe(("POST", "/identity/accounts/register/send-verification-email"));
        f.Provider.Requests.Select(static request => request.Method).Distinct().ShouldHaveSingleItem().ShouldBe("GET");
    }

    [Fact]
    public async Task A_vault_that_answers_nothing_is_unproven_everywhere_and_never_reported_healthy()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Down = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        foreach (var finding in new[] { "UNPROVEN https://vault.test/alive", "UNPROVEN https://vault.test/ answered no answer", "UNPROVEN https://vault.test/webauthn-connector.html answered no answer",
            "UNPROVEN https://vault.test/api/config", "UNPROVEN https://vault.test/identity/sso/prevalidate", "UNPROVEN https://vault.test/identity/accounts/register/send-verification-email" })
        {
            result.Output.ShouldContain(finding, StringComparison.Ordinal);
        }

        result.Output.ShouldNotContain("OK https://vault.test", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK self-registration", StringComparison.Ordinal);
        result.Output.ShouldContain("OK https://auth.test/application/o/vaultwarden/.well-known/openid-configuration", StringComparison.Ordinal);
        f.Vault.Down = false;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Open_registration_is_rejected_and_the_issued_token_is_not_printed()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Signups = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL self-registration is open: https://vault.test/identity/accounts/register/send-verification-email accepted a registration request (200). Set SIGNUPS_ALLOWED=false");
        f.Vault.Signups = false;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(400, """{"message":"Invalid email"}""")]
    [InlineData(404, "<html>not found</html>")]
    [InlineData(422, """{"message":"unprocessable"}""")]
    [InlineData(500, "boom")]
    public async Task A_registration_answer_that_is_not_the_refusal_proves_neither_open_nor_closed(int status, string body)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.RefusalStatus = (System.Net.HttpStatusCode)status;
        f.Vault.RefusalBody = body;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN https://vault.test/identity/accounts/register/send-verification-email: HTTP " + status);
        result.Output.ShouldNotContain("OK self-registration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_failure_on_the_single_sign_on_probe_is_unproven_not_off()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.SsoStatus = System.Net.HttpStatusCode.BadGateway;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN https://vault.test/identity/sso/prevalidate: HTTP 502");
        result.Output.ShouldNotContain("single sign-on is off", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Single_sign_on_that_is_off_is_rejected_and_the_token_of_a_working_one_is_not_printed()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Sso = false;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL https://vault.test/identity/sso/prevalidate: HTTP 400 and no token: single sign-on is off or not configured (SSO sign-in is not available)");
        f.Vault.Sso = true;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(null, "no X-Frame-Options at all")]
    [InlineData("SAMEORIGIN", "X-Frame-Options: SAMEORIGIN")]
    public async Task A_vault_that_can_be_framed_is_rejected_whichever_header_is_missing(string? header, string reading)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.FrameGuard = header;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL https://vault.test/ answers {reading}, so the vault is framable", "OK /webauthn-connector.html is framable");
        f.Vault.FrameGuard = "deny";
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("DENY")]
    [InlineData("ALLOW-FROM https://elsewhere.test")]
    public async Task A_framing_guard_that_returned_to_the_two_step_iframe_is_rejected(string header)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.ConnectorGuard = header;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL https://vault.test/webauthn-connector.html answers X-Frame-Options: {header}. The two-step login prompt is a same-origin iframe", "OK https://vault.test/ answers X-Frame-Options: DENY");
        f.Vault.ConnectorGuard = "SAMEORIGIN";
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task The_headers_of_an_error_page_prove_nothing_about_the_vault()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.RootStatus = System.Net.HttpStatusCode.BadGateway;
        f.Vault.ConnectorStatus = System.Net.HttpStatusCode.NotFound;
        f.Vault.AliveStatus = System.Net.HttpStatusCode.Found;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN https://vault.test/ answered HTTP 502, expected 200: the clickjacking guard could not be checked", "UNPROVEN https://vault.test/webauthn-connector.html answered HTTP 404, expected 200: the two-step iframe could not be checked", "FAIL https://vault.test/alive: HTTP 302, expected 200");
    }

    [Fact]
    public async Task A_security_key_host_that_moved_is_rejected_and_an_unreadable_configuration_is_unproven()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Domain = "https://vault-moved.test";

        // Act
        var moved = await f.Run();

        // Assert
        moved.ShouldNotLeakSecrets();
        moved.ShouldFailVerificationReporting("FAIL WebAuthn rp_id moved: the server serves 'vault-moved.test', the security keys were enrolled against 'vault.test'");
        f.Vault.ConfigIsHtml = true;
        var html = await f.Run();
        html.ShouldNotLeakSecrets();
        html.Output.ShouldContain("UNPROVEN https://vault.test/api/config: HTTP 200, no environment.vault in the answer", StringComparison.Ordinal);
        html.Output.ShouldNotContain("OK WebAuthn", StringComparison.Ordinal);
        f.Vault.ConfigIsHtml = false;
        f.Vault.Domain = "https://vault.test";
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_discovery_issuer_that_is_not_the_declared_one_fails()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Provider.Issuer = "https://auth.test/application/o/other/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("issuer is 'https://auth.test/application/o/other/', not the declared 'https://auth.test/application/o/vaultwarden/'", "OK https://vault.test/alive -> 200");
        f.Provider.Down = true;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.Output.ShouldContain("FAIL https://auth.test/application/o/vaultwarden/.well-known/openid-configuration: discovery answered no answer", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_declared_security_key_host_that_check_is_not_made()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act
        var result = await f.Run(VaultwardenSmokeFixture.Declaration.Replace("webauthnRpId: vault.test\n", string.Empty, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Vault.Requests.ShouldNotContain(static request => request.Path == "/api/config");
    }

    [Fact]
    public async Task A_server_that_never_answers_is_cut_off_by_the_per_request_deadline()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Hang = true;

        // Act
        var result = await f.Run(timeout: "0.2");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN https://vault.test/alive: no answer within the deadline");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("Infinity")]
    public async Task An_unusable_timeout_is_refused_before_any_request(string timeout)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act, Assert
        var smokeRun = await f.Run(timeout: timeout);
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(2);
        f.Transports.ShouldBe(0);
    }

    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("server: https://vault.test", "server: http://vault.test")]
    [InlineData("server: https://vault.test", "server: https://vault.test/x")]
    [InlineData("webauthnRpId: vault.test", "webauthnRpId: Vault.Test")]
    [InlineData("webauthnRpId: vault.test", "webauthnRpId: https://vault.test")]
    [InlineData("webauthnRpId: vault.test", "webauthnRpId: ~")]
    [InlineData("provider: https://auth.test", "provider: http://auth.test")]
    [InlineData("slug: vaultwarden", "slug: 'a b'")]
    [InlineData("slug: vaultwarden", "slug: ../x")]
    [InlineData("sso:", "sso: !tagged")]
    [InlineData("sso:", "password: hunter2\nsso:")]
    public async Task Invalid_declarations_never_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act
        var data = VaultwardenSmokeFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(VaultwardenSmokeFixture.Declaration);
        var result = await f.Run(data);
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting("Invalid Vaultwarden smoke declaration");
        f.Transports.ShouldBe(0);
        f.Vault.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_and_an_oversized_file_are_refused_without_a_request()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act, Assert
        var smokeRun = await f.Run(missing: true);
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.Output.ShouldContain("Invalid Vaultwarden smoke declaration.", StringComparison.Ordinal);
        var secondSmokeRun = await f.Run("version: 1\n# " + new string('x', 300_000));
        secondSmokeRun.ShouldNotLeakSecrets();
        secondSmokeRun.Output.ShouldContain("Invalid Vaultwarden smoke declaration", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task The_real_transport_reports_a_refused_connection_as_unproven()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act
        var result = await f.Run(VaultwardenSmokeFixture.Declaration.Replace("https://vault.test", "http://127.0.0.1:1", StringComparison.Ordinal).Replace("https://auth.test", "http://127.0.0.1:1", StringComparison.Ordinal), real: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN http://127.0.0.1:1/alive");
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }
}
