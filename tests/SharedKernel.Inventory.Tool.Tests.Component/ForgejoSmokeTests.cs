namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the Forgejo smoke check passes a healthy site with the declared requests only, and fails each fault by name.</summary>
public sealed class ForgejoSmokeTests
{
    [Fact]
    public async Task A_healthy_site_passes_and_only_the_credential_probe_is_a_post()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var line in new[] { "OK https://forge.test/api/healthz -> 200", "OK sign-in page offers the idp OIDC source", "OK no local registration link on the sign-in page",
            "OK https://forge.test/metrics -> 401 (the metrics bearer is required)", "OK https://auth.test/application/o/forge/.well-known/openid-configuration issuer=https://auth.test/application/o/forge/",
            "OK the forge-client OIDC client credential is accepted by the provider", "OK forge-admin break-glass password authenticates (/api/v1/user -> forge-admin)" })
        {
            result.Output.ShouldContain(line, StringComparison.Ordinal);
        }

        f.Forge.Requests.Select(static request => request.Method).Distinct().ShouldHaveSingleItem().ShouldBe("GET");
        f.Forge.Requests.Select(static request => request.Path).ShouldBe(["/api/healthz", "/user/login", "/metrics", "/api/v1/user"]);
        f.Provider.Requests.Where(static request => request.Method != "GET").ShouldHaveSingleItem().ShouldBe(("POST", "/application/o/token/"));
        f.Provider.TokensIssued.ShouldBe(0);
        f.Provider.Sessions.ShouldBe(0);
    }

    [Fact]
    public async Task A_provider_that_is_down_fails_the_OIDC_half_by_name_without_skipping_the_rest()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.Down = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("FAIL https://auth.test/application/o/forge/.well-known/openid-configuration: discovery answered no answer within the deadline", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN the OIDC credential was never tested: https://auth.test/application/o/token/", StringComparison.Ordinal);
        result.Output.ShouldContain("OK https://forge.test/api/healthz -> 200", StringComparison.Ordinal);
        result.Output.ShouldContain("OK sign-in page offers the idp OIDC source", StringComparison.Ordinal);
        result.Output.ShouldContain("OK forge-admin break-glass password authenticates", StringComparison.Ordinal);
        f.Provider.Down = false;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_client_secret_that_the_provider_no_longer_accepts_is_rejected_and_the_repaired_one_passes()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.RotateSecret("forge-client", "rotated-secret-value");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the provider refused the forge-client OIDC client credential (invalid_client)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK https://auth.test/application/o/forge/.well-known/openid-configuration", StringComparison.Ordinal);
        f.Provider.RotateSecret("forge-client", ForgejoSmokeFixture.ClientSecret);
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_discovery_issuer_that_is_not_the_declared_one_fails()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.Issuer = "https://elsewhere.test/application/o/forge/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("issuer is 'https://elsewhere.test/application/o/forge/', not the declared 'https://auth.test/application/o/forge/'", StringComparison.Ordinal);
        f.Provider.Issuer = null;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_forge_that_is_down_fails_every_forge_check_and_the_OIDC_half_still_passes()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.Down = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("FAIL https://forge.test/api/healthz: no answer within the deadline", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN https://forge.test/user/login: no answer within the deadline, or the connection failed, expected 200; the sign-in page and the absence of registration are unproven", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN the forge-admin login was never tested: no answer within the deadline", StringComparison.Ordinal);
        result.Output.ShouldContain("OK the forge-client OIDC client credential is accepted", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK no local registration link", StringComparison.Ordinal);
        f.Forge.Down = false;
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_break_glass_credential_is_rejected_naming_both_readings_and_the_repaired_one_passes()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.ChangePassword("forge-admin", "rotated-secret-value");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL Forgejo refused HTTP Basic as forge-admin (HTTP 401). Read it two ways, check both: (1) the break-glass password is no longer the live one, or (2) 2FA got enabled", StringComparison.Ordinal);
        f.Forge.ChangePassword("forge-admin", ForgejoSmokeFixture.AdminPassword);
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Two_factor_on_the_account_reads_as_a_rejection_too()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.TwoFactor = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("(2) 2FA got enabled on forge-admin", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_that_authenticates_as_somebody_else_is_rejected()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.ReportedLogin = "someone-else";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL /api/v1/user authenticated as 'someone-else', expected 'forge-admin'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ingress_error_page_with_status_200_is_not_health()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.HealthIsHtml = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL https://forge.test/api/healthz: 200, but the answer is not Forgejo's health report", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sign_in_page_without_the_source_or_with_registration_or_behind_a_redirect_fails()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.OffersSource = false;
        f.Forge.OffersRegistration = true;

        // Act
        var page = await f.Run();

        // Assert
        page.ShouldNotLeakSecrets();
        page.ExitCode.ShouldBe(1);
        page.Output.ShouldContain("FAIL https://forge.test/user/login: status 200, no idp source link", StringComparison.Ordinal);
        page.Output.ShouldContain("FAIL sign-in page still links local registration", StringComparison.Ordinal);
        f.Forge.OffersSource = true;
        f.Forge.OffersRegistration = false;
        f.Forge.LoginRedirects = true;
        var redirect = await f.Run();
        redirect.ShouldNotLeakSecrets();
        redirect.ExitCode.ShouldBe(2);
        redirect.Output.ShouldContain("UNPROVEN https://forge.test/user/login: HTTP 302, expected 200", StringComparison.Ordinal);
        redirect.Output.ShouldNotContain("OK no local registration link", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymous_metrics_fail_the_gate_and_so_does_any_other_status()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Forge.MetricsOpen = true;

        // Act
        var open = await f.Run();

        // Assert
        open.ShouldNotLeakSecrets();
        open.ExitCode.ShouldBe(1);
        open.Output.ShouldContain("an anonymous request got 200, expected 401; the forge serves its metrics to anyone", StringComparison.Ordinal);
        f.Forge.MetricsOpen = false;
        var missing = await f.Run(ForgejoSmokeFixture.Declaration);
        missing.ShouldNotLeakSecrets();
        missing.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_secret_is_unproven_by_name_and_the_discovery_check_still_runs()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Secrets["SSO_SECRET_REF"] = "TODO";
        f.Secrets.Remove("ADMIN_REF");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the OIDC client secret was never tested: the variable SSO_SECRET_REF is not set or is a placeholder", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN could not load the forge-admin password: the variable ADMIN_REF is not set or is a placeholder", StringComparison.Ordinal);
        result.Output.ShouldContain("OK https://auth.test/application/o/forge/.well-known/openid-configuration", StringComparison.Ordinal);
        f.Provider.Requests.ShouldNotContain(static request => request.Method == "POST");
    }

    [Fact]
    public async Task A_declaration_without_optional_sections_checks_only_health_and_the_sign_in_page()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();

        // Act
        var result = await f.Run("version: 1\nserver: https://forge.test\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.SecretReads.ShouldBe(0);
        f.Provider.Requests.ShouldBeEmpty();
        f.Forge.Requests.Select(static request => request.Path).ShouldBe(["/api/healthz", "/user/login"]);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_cut_off_by_the_per_request_deadline()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Hang = true;

        // Act
        var result = await f.Run(timeout: "0.2");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("FAIL https://forge.test/api/healthz: no answer within the deadline", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("Infinity")]
    public async Task An_unusable_timeout_is_refused_before_any_request(string timeout)
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();

        // Act, Assert
        var smokeRun = await f.Run(timeout: timeout);
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(2);
        f.Transports.ShouldBe(0);
    }
}
