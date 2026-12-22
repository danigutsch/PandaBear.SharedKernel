using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the refusal paths: a failed self-test sends nothing, a wrong password is tried once and never causes a registration, hostile or mismatching server settings are refused before a password-derived value is sent, and failures reveal no secret.</summary>
public sealed class VaultwardenSafetyTests
{
    [Fact]
    public async Task A_failed_self_test_stops_apply_before_any_request_or_registration()
    {
        // Arrange
        using var f = new VaultwardenFixture { SelfTest = static () => false };

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("self-test", StringComparison.OrdinalIgnoreCase);
        f.Server.Requests.ShouldBeEmpty();
        f.Server.Registrations.ShouldBe(0);
    }

    [Fact]
    public async Task The_self_test_runs_on_every_apply_and_the_real_one_passes()
    {
        // Arrange
        var runs = 0;
        using var f = new VaultwardenFixture { SelfTest = () => ++runs > 0 };

        // Act, Assert
        var firstApply = await f.Run("apply");
        firstApply.ShouldNotLeakSecrets();
        firstApply.ShouldNotHaveWrittenUnlessApplying();
        firstApply.ExitCode.ShouldBe(0);
        var secondApply = await f.Run("apply");
        secondApply.ShouldNotLeakSecrets();
        secondApply.ShouldNotHaveWrittenUnlessApplying();
        secondApply.ExitCode.ShouldBe(0);
        runs.ShouldBe(2);
        using var real = new VaultwardenFixture();
        var realApply = await real.Run("apply");
        realApply.ShouldNotLeakSecrets();
        realApply.ShouldNotHaveWrittenUnlessApplying();
        realApply.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_master_password_is_tried_once_and_never_registers_or_changes_anything()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Variables["MASTER_REF"] = "wrong-secret-value";
        f.Server.Writes.Clear();
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("not retried", StringComparison.Ordinal);
        f.Server.RefusedSignIns.ShouldBe(1);
        f.Server.Registrations.ShouldBe(1);
        f.Server.Writes.ShouldBe(["POST identity/accounts/register/send-verification-email", "POST identity/accounts/register/finish"]);
        result.Output.ShouldNotContain("wrong-secret-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_registration_a_refused_credential_is_a_failure_and_nothing_is_registered()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration.Replace("register: true", "register: false", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAILED", StringComparison.Ordinal);
        f.Server.Registrations.ShouldBe(0);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Registration_that_needs_mail_or_is_closed_is_reported_and_not_retried()
    {
        // Arrange
        using var mail = new VaultwardenFixture();
        mail.Server.MailVerification = true;

        // Act, Assert
        var applied = await mail.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(1);
        mail.Server.Registrations.ShouldBe(0);
        using var closed = new VaultwardenFixture();
        closed.Server.RegistrationClosed = true;
        var result = await closed.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("declined to register", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_announces_other_key_derivation_settings_receives_no_password_derived_value()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Requests.Clear();
        f.Server.PreloginOverride = new JsonObject { ["kdf"] = 0, ["kdfIterations"] = 100_000 };
        var result = await f.Run("verify");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("other key derivation settings", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain("POST identity/connect/token");
        f.Server.RefusedSignIns.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"kdf":7,"kdfIterations":600000}""")]
    [InlineData("""{"kdfIterations":600000}""")]
    [InlineData("""{"kdf":1,"kdfIterations":3}""")]
    [InlineData("""{"kdf":0}""")]
    [InlineData("""{"kdf":0,"kdfIterations":"many"}""")]
    public async Task Malformed_key_derivation_settings_are_refused_before_any_derivation_or_sign_in(string announced)
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Server.PreloginOverride = JsonNode.Parse(announced)!.AsObject();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        f.Server.Requests.ShouldBe(["POST identity/accounts/prelogin"]);
        f.Server.Registrations.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"kdf":1,"kdfIterations":3,"kdfMemory":4194304,"kdfParallelism":4}""")]
    [InlineData("""{"kdf":1,"kdfIterations":3,"kdfMemory":64,"kdfParallelism":1000000}""")]
    [InlineData("""{"kdf":1,"kdfIterations":1000000,"kdfMemory":64,"kdfParallelism":4}""")]
    [InlineData("""{"kdf":0,"kdfIterations":2147483647}""")]
    [InlineData("""{"kdf":0,"kdfIterations":1}""")]
    [InlineData("""{"kdf":0,"kdfIterations":5000}""")]
    public async Task Settings_that_the_tool_would_never_accept_are_only_a_mismatch_and_nothing_is_derived_under_them(string announced)
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Server.PreloginOverride = JsonNode.Parse(announced)!.AsObject();

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.ExitCode.ShouldBe(0);
        plan.Output.ShouldContain("PENDING account", StringComparison.Ordinal);
        f.Server.Requests.ShouldBe(["POST identity/accounts/prelogin"]);
        f.Server.Registrations.ShouldBe(0);
        var verified = await f.Run("verify");
        verified.ShouldNotLeakSecrets();
        verified.ShouldNotHaveWrittenUnlessApplying();
        verified.ExitCode.ShouldBe(1);
        f.Server.Requests.ShouldNotContain("POST identity/connect/token");
        f.Server.RefusedSignIns.ShouldBe(0);
    }

    [Fact]
    public async Task A_server_that_masks_an_unknown_address_with_invented_settings_still_gets_the_declared_account_registered()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Server.PreloginOverride = new JsonObject { ["kdf"] = 0, ["kdfIterations"] = 5000 };

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0);
        f.Server.Registrations.ShouldBe(1);
        f.Server.Account!["kdf"]!.GetValue<int>().ShouldBe(1);
        f.Server.Account["kdfIterations"]!.GetValue<int>().ShouldBe(2);
        f.Server.Account["kdfMemory"]!.GetValue<int>().ShouldBe(16);
    }

    [Fact]
    public async Task A_missing_organization_without_permission_to_create_one_is_a_failure_that_names_the_remedy()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var declaration = VaultwardenFixture.Declaration.Replace("name: Home", "name: Elsewhere", StringComparison.Ordinal).Replace("create: true", "create: false", StringComparison.Ordinal);
        f.Server.Writes.Clear();
        var result = await f.Run("apply", declaration);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("invite it as a manager with access to all collections", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        var planned = await f.Run("plan", declaration);
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task An_organization_is_created_only_when_the_declaration_allows_it()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration.Replace("create: true", "create: false", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        f.Server.OrganizationId.ShouldBeNull();
        var plan = await f.Run("plan");
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("PENDING organization 'Home': create", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.InternalServerError)]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests)]
    [InlineData(System.Net.HttpStatusCode.Redirect)]
    public async Task A_server_error_stops_the_run_with_no_secret_in_the_message(System.Net.HttpStatusCode status)
    {
        // Arrange
        using var f = new VaultwardenFixture { Failure = status };

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("stopped without further changes", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_returns_unusable_keys_is_refused_without_naming_which_part_failed()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Account!["userSymmetricKey"] = "2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
        var result = await f.Run("verify");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("do not open with the derived key", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_runtime_objects_that_hold_keys_never_print_them()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        using var key = f.OrganizationKey();
        var organization = new VaultwardenOrganization("id", key.Bytes);
        organization.ToString().ShouldBe("Vaultwarden organization");
        organization.Wipe();
        new VaultwardenSession(key, [1, 2, 3]).ToString().ShouldBe("Vaultwarden session");
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "values.yml");
        await File.WriteAllTextAsync(path, VaultwardenFixture.Declaration.Replace("MASTER_REF", "PW_VAR", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var site = await VaultwardenSiteReader.Read(path, TestContext.Current.CancellationToken);
        var values = await VaultwardenValues.Resolve(site, static _ => "pw", static (_, _) => Task.FromResult(Results.Result.Ok(Secrets.SecretBytes.CopyOf("v"u8))), TestContext.Current.CancellationToken);
        values.Value.ToString().ShouldBe("Vault values");
        values.Value.Dispose();
    }
}
