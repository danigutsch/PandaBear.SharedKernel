using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the exact requests of the Vaultwarden smoke check, the status boundaries that decide its verdicts, and the operator-facing text of each failure.</summary>
public sealed class VaultwardenSmokeRequestTests
{
    [Fact]
    public async Task The_registration_probe_posts_one_fixed_JSON_body_for_an_unroutable_address_and_nothing_else_is_posted()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        var run = await f.Run();
        run.ShouldNotLeakSecrets();

        // Act
        var post = f.Vault.Captured.Where(static request => request.Method == "POST").ShouldHaveSingleItem();

        // Assert
        post.Uri.AbsoluteUri.ShouldBe("https://vault.test/identity/accounts/register/send-verification-email");
        JsonNode.Parse(post.Body)!.ToJsonString().ShouldBe("""{"email":"smoke-probe@example.invalid","name":"","receiveMarketingEmails":false}""");
        post.Header("Content-Type").ShouldBe("application/json; charset=utf-8");
        post.Header("User-Agent").ShouldBe("inventory-vaultwarden-smoke/1");
        f.Provider.Requests.Select(static request => request.Method).Distinct().ShouldHaveSingleItem().ShouldBe("GET");
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(299, true)]
    [InlineData(300, false)]
    [InlineData(199, false)]
    public async Task Only_a_two_hundred_class_answer_to_the_registration_probe_means_open_registration(int status, bool open)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.RefusalStatus = (HttpStatusCode)status;
        f.Vault.RefusalBody = "anything";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.Contains("self-registration is open", StringComparison.Ordinal).ShouldBe(open);
        result.ExitCode.ShouldBe(open ? 1 : 2);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    public async Task A_refusal_must_say_that_registration_is_not_allowed_whatever_its_case(int status)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.RefusalStatus = (HttpStatusCode)status;
        f.Vault.RefusalBody = "REGISTRATION NOT ALLOWED";

        // Act, Assert
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.Output.ShouldContain("OK self-registration refused", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(499, "FAIL")]
    [InlineData(500, "UNPROVEN")]
    [InlineData(503, "UNPROVEN")]
    [InlineData(404, "FAIL")]
    public async Task A_single_sign_on_answer_is_unproven_from_five_hundred_and_rejected_below_it(int status, string verdict)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.SsoStatus = (HttpStatusCode)status;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain($"{verdict} https://vault.test/identity/sso/prevalidate", StringComparison.Ordinal);
        if (verdict == "FAIL")
        {
            result.Output.ShouldContain("and no token: single sign-on is off or not configured (", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_single_sign_on_answer_without_a_message_names_none()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.SsoBody = "{}";

        // Act, Assert
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.Output.ShouldContain("HTTP 200 and no token: single sign-on is off or not configured ()\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rejected_single_sign_on_answer_explains_the_fault_with_the_servers_own_message()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Sso = false;

        // Act, Assert
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.Output.ShouldContain("FAIL https://vault.test/identity/sso/prevalidate: HTTP 400 and no token: single sign-on is off or not configured (SSO sign-in is not available)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_framable_vault_and_a_guarded_connector_each_say_what_to_fix()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.FrameGuard = null;
        f.Vault.ConnectorGuard = "DENY";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("so the vault is framable. Only *connector.html is meant to be exempt (the two-step iframe); every other path must DENY. Check the matcher and the header block of the ingress that fronts Vaultwarden.", StringComparison.Ordinal);
        result.Output.ShouldContain("the login screen hangs forever with no error (the server logs only '2FA token not provided'). Vaultwarden strips this header here on purpose; something in front of it is putting it back.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_moved_security_key_host_says_how_to_recover()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.Domain = "https://moved.test";

        // Act, Assert
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.Output.ShouldContain("The browser refuses to prompt and the login screen hangs on 'verify your identity' forever while the server logs only '2FA token not provided'. Sign in with another two-step method, re-enroll every key from the live host, then declare the live host.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sso:\n  provider: https://auth.test\n  slug: Vault Warden", "Invalid Vaultwarden smoke declaration: sso.slug")]
    [InlineData("webauthnRpId: Vault.Test", "Invalid Vaultwarden smoke declaration: webauthnRpId must be a lower-case DNS host name.")]
    [InlineData("webauthnRpId: not_a_host!", "Invalid Vaultwarden smoke declaration: webauthnRpId must be a lower-case DNS host name.")]
    public async Task An_invalid_declaration_is_refused_by_name_before_any_request(string replacement, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(replacement);
        using var f = new VaultwardenSmokeFixture();
        var declaration = replacement.StartsWith("sso:", StringComparison.Ordinal)
            ? VaultwardenSmokeFixture.Declaration[..VaultwardenSmokeFixture.Declaration.IndexOf("sso:", StringComparison.Ordinal)] + replacement
            : VaultwardenSmokeFixture.Declaration.Replace("webauthnRpId: vault.test", replacement, StringComparison.Ordinal);

        // Act
        var result = await f.Run(declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task An_unreadable_declaration_says_so_without_the_reason_and_a_bad_timeout_names_the_range()
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();

        // Act
        var missing = await f.Run(missing: true);

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.Output.Trim().ShouldBe("Invalid Vaultwarden smoke declaration.");
        var smoke = await f.Run(timeout: "0");
        smoke.ShouldNotLeakSecrets();
        smoke.Output.Trim().ShouldBe("Supply a finite per-request timeout inside the supported timer range.");
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task The_help_describes_the_command_its_options_and_the_declaration()
    {
        // Arrange
        var root = new System.CommandLine.RootCommand { VaultwardenCommandLine.Create() };
        using var output = new InvariantStringWriter();

        // Act
        await root.Parse(["vaultwarden", "smoke", "--help"]).InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output }, TestContext.Current.CancellationToken);

        // Assert
        output.ToString().ShouldContain("Private versioned declaration of the vault origin, its single sign-on application and the optional security-key host.", StringComparison.Ordinal);
        output.ToString().ShouldContain("Prove the vault is alive, framing headers, security-key host, single sign-on, closed registration and the issuer. Makes no change; exits 1 when a check failed and 2 when one could not be proven.", StringComparison.Ordinal);
        using var top = new InvariantStringWriter();
        await root.Parse(["vaultwarden", "--help"]).InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = top }, TestContext.Current.CancellationToken);
        top.ToString().ShouldContain("Check a Vaultwarden deployment and keep its shared collection in step with a private versioned declaration.", StringComparison.Ordinal);
    }
}
