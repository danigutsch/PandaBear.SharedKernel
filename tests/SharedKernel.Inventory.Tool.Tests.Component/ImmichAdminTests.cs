using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the first administrator and the declared settings converge, and that each safeguard holds.</summary>
public sealed class ImmichAdminTests
{
    [Fact]
    public async Task Plan_on_a_fresh_instance_reports_the_pending_administrator_and_neither_signs_in_nor_writes()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.Run("admin", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("PENDING administrator ops@example.test does not exist; apply creates it", StringComparison.Ordinal);
        result.Output.ShouldContain("PENDING settings are read and converged once the administrator exists", StringComparison.Ordinal);
        f.Server.Requests.Select(static r => r.Path).ShouldBe(["server/config"]);
        f.Server.Initialized.ShouldBeFalse();
    }

    [Fact]
    public async Task Verify_fails_before_apply_and_never_creates_the_administrator()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.Run("admin", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("DRIFT administrator ops@example.test does not exist", StringComparison.Ordinal);
        f.Server.Requests.Select(static r => r.Path).ShouldNotContain("auth/admin-sign-up");
        f.Server.Initialized.ShouldBeFalse();
    }

    [Fact]
    public async Task Apply_creates_the_administrator_converges_the_settings_and_reads_back_a_match()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.Run("admin", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("CHANGED bootstrap administrator ops@example.test", StringComparison.Ordinal);
        result.Output.ShouldContain("OK Immich matches the declared administrator and settings", StringComparison.Ordinal);
        var signUp = f.Server.Requests.Where(static r => r.Path == "auth/admin-sign-up").ShouldHaveSingleItem();
        JsonNode.Parse(signUp.Body!)!["name"]!.GetValue<string>().ShouldBe("Site Admin");
        f.Server.AdminEmail.ShouldBe(ImmichFixture.AdminEmail);
        f.Server.Config["oauth"]!["clientId"]!.GetValue<string>().ShouldBe("photos");
        f.Server.Config["oauth"]!["clientSecret"]!.GetValue<string>().ShouldBe(FakeImmich.ClientSecret);
        f.Server.Config["machineLearning"]!["urls"]!.ToJsonString().ShouldBe("[\"http://ml.example.test:3003\"]");
        f.Server.Config["job"]!["thumbnailGeneration"]!["concurrency"]!.GetValue<int>().ShouldBe(2);
        var planRun = await f.Run("admin", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.Output.ShouldNotContain("PENDING", StringComparison.Ordinal);
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_second_apply_changes_nothing()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        var before = f.Server.Requests.Count;
        var second = await f.Run("admin", "apply");
        second.ShouldNotLeakSecrets();
        second.ExitCode.ShouldBe(0, second.Output);
        second.Output.ShouldNotContain("CHANGED", StringComparison.Ordinal);
        f.Server.Requests.Skip(before).Where(static r => r.Method == "PUT").ShouldBeEmpty();
    }

    [Fact]
    public async Task Settings_are_merged_into_the_live_document_so_undeclared_keys_survive()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["storageTemplate"]!["hashVerificationEnabled"]!.GetValue<bool>().ShouldBeTrue();
        f.Server.Config["oauth"]!["timeout"]!.GetValue<int>().ShouldBe(30000);
        f.Server.Config["ffmpeg"]!["crf"]!.GetValue<int>().ShouldBe(23);
        f.Server.Config["job"]!["smartSearch"]!["concurrency"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public async Task One_changed_setting_yields_a_plan_naming_only_that_setting()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["buttonText"] = "Changed in the interface";
        var result = await f.Run("admin", "plan");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldHaveSingleItem().ShouldContain("oauth.buttonText", StringComparison.Ordinal);
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(1);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.Output.ShouldContain("CHANGED settings (1 value(s))", StringComparison.Ordinal);
        f.Server.Config["oauth"]!["buttonText"]!.GetValue<string>().ShouldBe("Sign in with Example");
    }

    [Fact]
    public async Task The_mobile_override_turned_on_live_is_drift_because_the_empty_redirect_is_declared()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["mobileOverrideEnabled"] = true;
        f.Server.Config["oauth"]!["mobileRedirectUri"] = "https://elsewhere.example.test/cb";
        var result = await f.Run("admin", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT oauth.mobileOverrideEnabled: true (want false)", StringComparison.Ordinal);
        result.Output.ShouldContain("DRIFT oauth.mobileRedirectUri:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_client_secret_is_drift_and_neither_value_is_ever_printed()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientSecret"] = "rotated-in-the-interface";
        var result = await f.Run("admin", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT oauth.clientSecret: does not match the declared secret", StringComparison.Ordinal);
        result.Output.ShouldNotContain("rotated-in-the-interface", StringComparison.Ordinal);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientSecret"]!.GetValue<string>().ShouldBe(FakeImmich.ClientSecret);
    }

    [Fact]
    public async Task A_stored_client_secret_that_is_not_text_or_a_missing_OAuth_section_is_drift_and_apply_repairs_it()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientSecret"] = 5;
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain("DRIFT oauth.clientSecret: does not match the declared secret", StringComparison.Ordinal);
        f.Server.Config.Remove("oauth");
        var secondVerifyRun = await f.Run("admin", "verify");
        secondVerifyRun.ShouldNotLeakSecrets();
        secondVerifyRun.ExitCode.ShouldBe(1);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientSecret"]!.GetValue<string>().ShouldBe(FakeImmich.ClientSecret);
    }

    [Fact]
    public async Task A_declared_local_sign_in_section_is_merged_with_the_forced_value()
    {
        // Arrange
        using var f = new ImmichFixture();
        var declaration = ImmichFixture.Declaration.Replace("  storageTemplate:", "  passwordLogin:\n    enabled: true\n  storageTemplate:", StringComparison.Ordinal);

        // Act
        var result = await f.RunWith(declaration, ["admin", "apply", "--site", "{site}"], CancellationToken.None);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Config["passwordLogin"]!["enabled"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task The_local_sign_in_form_stays_on_even_when_the_declaration_says_nothing_about_it()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["passwordLogin"]!["enabled"] = false;
        var verify = await f.Run("admin", "verify");
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldContain("DRIFT passwordLogin.enabled: false (want true)", StringComparison.Ordinal);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Server.Config["passwordLogin"]!["enabled"]!.GetValue<bool>().ShouldBeTrue();
        f.Server.Config.Remove("passwordLogin");
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain("DRIFT passwordLogin.enabled: <unset> (want true)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_live_section_is_drift_and_apply_creates_it()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config.Remove("machineLearning");
        f.Server.Config["backup"] = new JsonObject();
        var verify = await f.Run("admin", "verify");
        verify.ShouldNotLeakSecrets();
        verify.Output.ShouldContain("DRIFT machineLearning.urls: <unset>", StringComparison.Ordinal);
        verify.Output.ShouldContain("DRIFT backup.database.cronExpression: <unset>", StringComparison.Ordinal);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Server.Config["backup"]!["database"]!["keepLastAmount"]!.GetValue<int>().ShouldBe(14);
    }

    [Fact]
    public async Task A_wrong_credential_fails_without_changing_anything_and_the_retry_succeeds()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientId"] = "drifted";
        f.Environment["IMMICH_PASSWORD_REF"] = "wrong-password";
        var failed = await f.Run("admin", "apply");
        failed.ShouldNotLeakSecrets();
        failed.ExitCode.ShouldBe(2);
        failed.Output.ShouldContain("An administrator already exists with another identity or password; nothing was changed.", StringComparison.Ordinal);
        f.Server.Config["oauth"]!["clientId"]!.GetValue<string>().ShouldBe("drifted");
        f.Server.Requests.Select(static r => r.Path).Count(static path => path == "auth/admin-sign-up").ShouldBe(1);
        f.Environment["IMMICH_PASSWORD_REF"] = FakeImmich.Password;
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientId"]!.GetValue<string>().ShouldBe("photos");
    }

    [Fact]
    public async Task An_administrator_who_already_exists_with_another_identity_is_never_replaced_or_changed()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        f.Server.SeedAdministrator("someone.else@example.test", "another-password", "Someone Else");

        // Assert
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var result = await f.Run("admin", verb);
            result.ShouldNotLeakSecrets();
            result.ExitCode.ShouldBe(2, verb + result.Output);
        }

        f.Server.Requests.Select(static r => r.Path).ShouldNotContain("auth/admin-sign-up");
        f.Server.Writes.ShouldBeEmpty();
        f.Server.AdminEmail.ShouldBe("someone.else@example.test");
        f.Server.Logins.ShouldBe(0);
    }

    [Fact]
    public async Task A_declared_person_with_an_account_becomes_an_administrator_and_one_without_is_not_drift()
    {
        // Arrange
        using var f = new ImmichFixture();
        f.Server.AddUser("u-alice", "Alice@Example.test", isAdmin: false);
        f.Server.AddUser("u-carol", "carol@example.test", isAdmin: false);

        // Act
        var plan = await f.Run("admin", "plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.Output.ShouldNotContain("alice", StringComparison.OrdinalIgnoreCase);
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        var verify = await f.Run("admin", "verify");
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(0, verify.Output);
        f.Server.IsAdmin("u-alice").ShouldBeTrue();
        f.Server.IsAdmin("u-carol").ShouldBeFalse();
    }

    [Fact]
    public async Task A_person_who_has_not_signed_in_yet_is_pending_and_converges_late()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
        f.Server.AddUser("u-bob", "bob@example.test", isAdmin: false);
        var drift = await f.Run("admin", "verify");
        drift.ShouldNotLeakSecrets();
        drift.ExitCode.ShouldBe(1);
        drift.Output.ShouldContain("DRIFT bob@example.test: not an Immich administrator", StringComparison.Ordinal);
        var apply = await f.Run("admin", "apply");
        apply.ShouldNotLeakSecrets();
        apply.Output.ShouldContain("CHANGED bob@example.test -> Immich administrator", StringComparison.Ordinal);
        f.Server.IsAdmin("u-bob").ShouldBeTrue();
    }

    [Fact]
    public async Task The_administrator_display_name_is_declared_too()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.AdminName = "Renamed in the interface";
        var verify = await f.Run("admin", "verify");
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldContain("DRIFT administrator display name should be Site Admin", StringComparison.Ordinal);
        var secondApplyRun = await f.Run("admin", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.Output.ShouldContain("CHANGED administrator display name", StringComparison.Ordinal);
        f.Server.AdminName.ShouldBe("Site Admin");
    }

    [Fact]
    public async Task Apply_requires_the_reread_to_match_so_a_write_the_server_ignores_fails()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Config["oauth"]!["clientId"] = "drifted";
        f.Server.IgnoreConfigWrites = true;
        var result = await f.Run("admin", "apply");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT oauth.clientId", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_session_is_ended_after_every_run_that_signed_in_including_a_failed_one()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        var planRun = await f.Run("admin", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(0);
        var verifyRun = await f.Run("admin", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
        f.Server.Fail("GET", "system-config", HttpStatusCode.InternalServerError);
        var failed = await f.Run("admin", "verify");
        failed.ShouldNotLeakSecrets();
        failed.ExitCode.ShouldBe(2);
        failed.Output.ShouldContain("Immich did not confirm the declared state (HTTP 500)", StringComparison.Ordinal);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
    }

    [Fact]
    public async Task A_session_that_cannot_be_ended_is_reported_rather_than_hidden()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Fail("POST", "auth/logout", HttpStatusCode.BadGateway);
        var result = await f.Run("admin", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("COULD NOT END the Immich session (HTTP 502); it expires on its own.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_credential_stops_the_command_before_any_request()
    {
        // Arrange
        using var f = new ImmichFixture();
        f.Environment.Remove("IMMICH_SECRET_REF");

        // Act
        var result = await f.Run("admin", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("A credential named by the declaration is missing from the environment.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
        f.Environment.Remove("IMMICH_PASSWORD_REF");
        var planRun = await f.Run("admin", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declaration_without_settings_manages_only_the_administrator()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.RunWith(ImmichDeclarations.WithoutSettings, ["admin", "apply", "--site", "{site}"], CancellationToken.None);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Config["oauth"]!["enabled"]!.GetValue<bool>().ShouldBeFalse();
        f.Server.Requests.Where(static r => r.Path == "system-config" && r.Method == "PUT").ShouldBeEmpty();
        f.SecretReads.ShouldBe(1);
    }

    [Fact]
    public async Task A_byte_order_mark_is_accepted_and_a_declaration_with_no_admin_section_is_refused_for_admin_commands()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var planRun = await f.RunWith(ImmichFixture.Declaration, ["admin", "plan", "--site", "{site}"], CancellationToken.None, bom: true);
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(0);
        var result = await f.RunWith(ImmichDeclarations.PhotosOnly, ["admin", "plan", "--site", "{site}"], CancellationToken.None);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("has no admin section.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://photos.example.test", "http://photos.example.test")]
    [InlineData("https://photos.example.test", "https://user:pw@photos.example.test")]
    [InlineData("https://photos.example.test", "https://photos.example.test/api")]
    [InlineData("passwordRef: IMMICH_PASSWORD_REF", "passwordRef: PASSWORD=literal-value")]
    [InlineData("passwordRef: IMMICH_PASSWORD_REF", "passwordRef: two words")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("    - bob@example.test", "    - ops@example.test")]
    [InlineData("    - bob@example.test", "    - alice@example.test")]
    [InlineData("    - bob@example.test", "    - not-an-address")]
    [InlineData("clientSecretRef: IMMICH_SECRET_REF", "clientSecret: literal-secret")]
    [InlineData("clientSecretRef: IMMICH_SECRET_REF", "clientSecretRef: SECRET=literal")]
    [InlineData("    autoLaunch: false", "    autoLaunch: false\n    smtpPassword: literal")]
    [InlineData("    autoLaunch: false", "    autoLaunch: ~")]
    [InlineData("    autoLaunch: false", "    autoLaunch:\n      a:\n        b:\n          c:\n            d: 1")]
    [InlineData("  ffmpeg:\n    accel: qsv", "  unknownSection:\n    accel: qsv")]
    [InlineData("    accel: qsv", "    accel: qsv\n    accel: vaapi")]
    [InlineData("  ffmpeg:", "  passwordLogin:\n    enabled: false\n  ffmpeg:")]
    [InlineData("  ffmpeg:\n    accel: qsv\n    accelDecode: true", "  ffmpeg: []")]
    [InlineData("settings:", "extra: 1\nsettings:")]
    public async Task An_invalid_declaration_stops_every_command_before_a_credential_is_read_or_a_request_is_sent(string from, string to)
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.RunWith(ImmichDeclarations.Replace(from, to), ["admin", "apply", "--site", "{site}"], CancellationToken.None);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseTheImmichDeclarationUnused(f);
    }

    [Fact]
    public async Task Settings_without_an_administrator_to_apply_them_are_refused_and_an_oversized_file_is_refused()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var noAdmin = ImmichFixture.Declaration[..ImmichFixture.Declaration.IndexOf("admin:", StringComparison.Ordinal)] + ImmichFixture.Declaration[ImmichFixture.Declaration.IndexOf("settings:", StringComparison.Ordinal)..];
        var planRun = await f.RunWith(noAdmin, ["admin", "plan", "--site", "{site}"], CancellationToken.None);

        // Assert
        planRun.ShouldNotLeakSecrets();
        planRun.Output.ShouldContain("settings need an admin section", StringComparison.Ordinal);
        var huge = ImmichFixture.Declaration + new string('#', 300_000);
        var secondPlanRun = await f.RunWith(huge, ["admin", "plan", "--site", "{site}"], CancellationToken.None);
        secondPlanRun.ShouldNotLeakSecrets();
        secondPlanRun.Output.ShouldContain("larger than 256 KiB", StringComparison.Ordinal);
        var thirdPlanRun = await f.RunWith(ImmichFixture.Declaration, ["admin", "plan", "--site", Path.Join(f.Root, "missing.yml")], CancellationToken.None);
        thirdPlanRun.ShouldNotLeakSecrets();
        thirdPlanRun.Output.ShouldContain("Invalid Immich site declaration.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("users/me", "[]")]
    [InlineData("admin/users", "{}")]
    [InlineData("system-config", "[]")]
    [InlineData("server/config", "[]")]
    [InlineData("server/config", "{\"isInitialized\":\"yes\"}")]
    public async Task A_response_in_the_wrong_shape_fails_without_assuming_a_state(string fragment, string body)
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act, Assert
        var applyRun = await f.Run("admin", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Replace(fragment, body);
        var result = await f.Run("admin", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
    }
}
