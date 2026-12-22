namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the recovery read signs the existing test identity in, exchanges a code for tokens and reads the vault item without provisioning, without lockout side effects and without disclosing a secret.</summary>
public sealed class RecoveryTests
{
    [Fact]
    public async Task A_healthy_authentik_passes_every_proof_and_waits_for_a_fresh_authenticator_step()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var line in new[] { "OK tester signed in with password and authenticator code; the session identifies it", "OK discovery of app-one: issuer and token endpoint are this origin's",
            "OK app-one authorization: a code was returned to the registered callback with the original state", "OK token exchange: client-one received an access token and an ID token bound to this request",
            "OK user info: the access token names tester and the same subject as the ID token", "OK forward authentication: https://app.test/ admits tester", "OK the session that this check opened was ended" })
        {
            result.Output.ShouldContain(line, StringComparison.Ordinal);
        }

        f.Waited.ShouldBeGreaterThan(TimeSpan.Zero);
        f.Authentik.SignedIn.ShouldBeFalse();
        f.Vault.Requests.ShouldBeEmpty();
        f.Authentik.Requests.Where(static request => request.Method == "POST").Select(static request => request.Path).Distinct().Order().ToArray().ShouldBe(["/api/v3/flows/executor/default-authentication-flow/", "/application/o/token/"]);
        f.Authentik.Requests.Select(static request => request.Method).Distinct().Order().ToArray().ShouldBe(["GET", "POST"]);
    }

    [Fact]
    public async Task A_wrong_password_is_rejected_at_its_stage_and_nothing_further_is_tried()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets["TEST_PASSWORD_REF"] = "wrong-value";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL authentik refused the tester credential in the flow (password stage)");
        f.Authentik.Posts.ShouldBe(2);
        f.Authentik.Requests.ShouldNotContain(static request => request.Path.StartsWith("/application/o/", StringComparison.Ordinal));
        f.Authentik.SignedIn.ShouldBeFalse();
    }

    [Fact]
    public async Task A_wrong_authenticator_secret_is_rejected_at_the_second_factor()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets["TEST_TOTP_REF"] = "MFRGGZDFMZTWQ2LK";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL authentik refused the tester credential in the flow (second factor stage)");
        f.Authentik.Posts.ShouldBe(3);
    }

    [Fact]
    public async Task A_flow_without_a_second_factor_does_not_prove_the_identity()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.SecondStage = null;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the flow completed without asking for the second factor, so the identity's authenticator was never proven");
    }

    [Fact]
    public async Task A_session_that_names_another_user_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.Reported = "someone-else";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the flow completed but the session identifies 'someone-else', not 'tester'");
    }

    [Fact]
    public async Task A_consent_stage_is_refused_and_never_granted()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ConsentRequired = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the provider flow of app-one asks for consent, enrollment or another step that this check never grants");
        f.Authentik.Posts.ShouldBe(3);
    }

    [Fact]
    public async Task A_discovery_issuer_on_another_origin_is_rejected_before_any_secret_is_sent()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.Issuer = "https://elsewhere.test/application/o/app-one/";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the discovery document is not this origin's, with its own issuer and token endpoint (HTTP 200)");
        f.Authentik.Requests.ShouldNotContain(static request => request.Path == "/application/o/token/");
    }

    [Fact]
    public async Task A_wrong_client_secret_is_refused_by_the_token_endpoint()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets["TEST_CLIENT_SECRET_REF"] = "other-secret";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the token request of client-one issued no access token and ID token (HTTP 400)", "OK the session that this check opened was ended");
    }

    [Fact]
    public async Task An_ID_token_that_is_not_bound_to_this_request_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.WrongNonce = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the ID token of client-one is not bound to this request");
    }

    [Fact]
    public async Task Forward_authentication_that_does_not_admit_the_identity_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ForwardAdmits = false;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL forward authentication for https://app.test/ answered HTTP 401");
    }

    [Fact]
    public async Task A_session_that_survives_the_invalidation_flow_is_reported_so_that_it_can_be_ended()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.SessionSurvives = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN the session that this check opened is still valid; end it in the admin interface");
    }

    [Fact]
    public async Task An_unresolvable_sign_in_flow_and_a_server_that_does_not_answer_are_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.NoFlow = true;

        // Act, Assert
        var run = await f.Run("authentik");
        run.ShouldNotLeakSecrets();
        run.Output.ShouldContain("UNPROVEN the default authentication flow could not be resolved", StringComparison.Ordinal);
        f.Authentik.NoFlow = false;
        f.Authentik.Down = true;
        var down = await f.Run("authentik");
        down.ShouldNotLeakSecrets();
        down.ShouldBeUnprovenReporting("UNPROVEN the default authentication flow could not be resolved");
        down.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_credential_is_unproven_by_name_and_nothing_is_sent()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets["TEST_TOTP_REF"] = "TODO";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN nothing was read: the variable TEST_TOTP_REF is not set or is a placeholder");
        f.Transports.ShouldBe(0);
        f.Secrets["TEST_TOTP_REF"] = "not base32 !";
        var shape = await f.Run("authentik");
        shape.ShouldNotLeakSecrets();
        shape.Output.ShouldContain("UNPROVEN the variable TEST_TOTP_REF does not hold a base32 authenticator secret", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
        f.Authentik.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_healthy_vault_passes_without_decrypting_anything_and_the_only_post_is_the_API_key_sign_in()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK the test account signed in and is the declared account", StringComparison.Ordinal);
        result.Output.ShouldContain("OK the declared vault item exists and its name and notes are well-formed encrypted strings (nothing was decrypted)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK the declared attachment is served, and its encrypted bytes have the recorded digest", StringComparison.Ordinal);
        f.Vault.Requests.Where(static request => request.Method == "POST").ShouldHaveSingleItem().ShouldBe(("POST", "/identity/connect/token"));
        f.Authentik.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deleted_item_is_rejected_and_so_is_one_that_is_in_the_trash_or_shared()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.ItemMissing = true;

        // Act
        var missing = await f.Run("vaultwarden");

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.ShouldFailVerificationReporting("FAIL the declared vault item is not served (HTTP 404)");
        f.Vault.ItemMissing = false;
        f.Vault.DeletedDate = "2026-01-01T00:00:00Z";
        var deleted = await f.Run("vaultwarden");
        deleted.ShouldNotLeakSecrets();
        deleted.Output.ShouldContain("not the account's own live item", StringComparison.Ordinal);
        f.Vault.DeletedDate = null;
        f.Vault.OrganizationId = "org";
        var organizationOwned = await f.Run("vaultwarden");
        organizationOwned.ShouldNotLeakSecrets();
        organizationOwned.Output.ShouldContain("not the account's own live item", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_API_key_is_rejected_after_exactly_one_attempt()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets["TEST_API_KEY_REF"] = "wrong-value";

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the test account's API key was not accepted (HTTP 400)");
        f.Vault.Failures.ShouldBe(1);
        f.Vault.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_profile_of_another_account_or_a_failing_profile_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.Email = "other@example.test";

        // Act, Assert
        var otherAccount = await f.Run("vaultwarden");
        otherAccount.ShouldNotLeakSecrets();
        otherAccount.Output.ShouldContain("the signed-in profile is not the declared account", StringComparison.Ordinal);
        f.Vault.ProfileFails = true;
        var failedProfile = await f.Run("vaultwarden");
        failedProfile.ShouldNotLeakSecrets();
        failedProfile.Output.ShouldContain("FAIL the signed-in profile is not the declared account (HTTP 500)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_item_whose_notes_or_key_are_not_encrypted_strings_is_rejected_as_damaged()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.Notes = null;

        // Act, Assert
        var missingNotes = await f.Run("vaultwarden");
        missingNotes.ShouldNotLeakSecrets();
        missingNotes.Output.ShouldContain("its name, notes or key is not a well-formed encrypted string", StringComparison.Ordinal);
        f.Vault.Notes = FakeRecoveryVault.Encrypted;
        f.Vault.Key = "plain";
        var plainKey = await f.Run("vaultwarden");
        plainKey.ShouldNotLeakSecrets();
        plainKey.Output.ShouldContain("its name, notes or key is not a well-formed encrypted string", StringComparison.Ordinal);
        f.Vault.Key = FakeRecoveryVault.Encrypted;
        var restored = await f.Run("vaultwarden");
        restored.ShouldNotLeakSecrets();
        restored.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_attachment_with_other_bytes_or_that_is_missing_or_unlisted_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.Attachment = "tampered";

        // Act, Assert
        var tampered = await f.Run("vaultwarden");
        tampered.ShouldNotLeakSecrets();
        tampered.Output.ShouldContain("FAIL the declared attachment is served with other bytes than were recorded", StringComparison.Ordinal);
        f.Vault.Attachment = FakeRecoveryVault.AttachmentBytes;
        f.Vault.AttachmentMissing = true;
        var notServed = await f.Run("vaultwarden");
        notServed.ShouldNotLeakSecrets();
        notServed.Output.ShouldContain("FAIL the declared attachment is not served (HTTP 404)", StringComparison.Ordinal);
        f.Vault.AttachmentMissing = false;
        f.Vault.ListedAttachment = "44444444-4444-4444-8444-444444444444";
        var unlisted = await f.Run("vaultwarden");
        unlisted.ShouldNotLeakSecrets();
        unlisted.Output.ShouldContain("FAIL the declared attachment is not listed exactly once on the item", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_vault_that_does_not_answer_or_answers_nonsense_is_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.Down = true;

        // Act
        var down = await f.Run("vaultwarden");

        // Assert
        down.ShouldNotLeakSecrets();
        down.ShouldBeUnprovenReporting("UNPROVEN the test account's API key was not accepted: no answer within the deadline");
        down.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
        f.Vault.Down = false;
        f.Vault.TokenMalformed = true;
        var run = await f.Run("vaultwarden");
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_cut_off_by_the_per_request_deadline()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Hang = true;

        // Act
        var result = await f.Run("vaultwarden", timeout: "0.2");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN the test account's API key was not accepted");
    }

    [Fact]
    public async Task A_missing_API_key_is_unproven_by_name_and_no_transport_is_opened()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Secrets.Remove("TEST_API_KEY_REF");

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN nothing was read: the variable TEST_API_KEY_REF is not set or is a placeholder");
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_service_without_a_section_is_refused()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var only = RecoveryFixture.Declaration[..RecoveryFixture.Declaration.IndexOf("vaultwarden:", StringComparison.Ordinal)];

        // Act
        var result = await f.Run("vaultwarden", only);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting("The declaration has no vaultwarden section.");
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declared_address_pins_the_transport_and_no_address_does_not()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var pinned = RecoveryFixture.Declaration.Replace("server: https://vault.test", "server: https://vault.test\n  address: 192.0.2.7", StringComparison.Ordinal);
        var pinnedRun = await f.Run("vaultwarden", pinned);

        // Assert
        pinnedRun.ShouldNotLeakSecrets();
        pinnedRun.ExitCode.ShouldBe(0);
        var unpinnedRun = await f.Run("vaultwarden");
        unpinnedRun.ShouldNotLeakSecrets();
        unpinnedRun.ExitCode.ShouldBe(0);
        f.Pins.ShouldBe([System.Net.IPAddress.Parse("192.0.2.7"), null]);
    }

    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("server: https://auth.test", "server: http://auth.test")]
    [InlineData("username: tester", "username: 'bad user'")]
    [InlineData("passwordRef: TEST_PASSWORD_REF", "passwordRef: PASSWORD=x")]
    [InlineData("passwordRef: TEST_PASSWORD_REF", "password: x")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: http://app.test/callback")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://app.test/callback?x=1")]
    [InlineData("slug: app-one", "slug: '../x'")]
    [InlineData("forwardAuth: https://app.test", "forwardAuth: app.test")]
    [InlineData("server: https://vault.test", "server: https://vault.test\n  address: 0.0.0.0")]
    [InlineData("server: https://vault.test", "server: https://vault.test\n  address: not-an-address")]
    [InlineData("email: tester@example.test", "email: not-an-email")]
    [InlineData("userId: 11111111-1111-4111-8111-111111111111", "userId: 1")]
    [InlineData("userId: 11111111-1111-4111-8111-111111111111", "userId: 11111111-1111-4111-8111-11111111111G")]
    [InlineData("apiKeyRef: TEST_API_KEY_REF", "apiKey: x")]
    [InlineData("sha256: ", "sha256: ABC")]
    [InlineData("vaultwarden:", "extra: 1\nvaultwarden:")]
    [InlineData("username: tester", "username: ~")]
    [InlineData("username: tester", "username: a-user-name-that-is-far-too-long-a-user-name-that-is-far-too-long-a-user-name-that-is-far-too-long")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://u@app.test/callback")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://app.test/callback#x")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: not a uri")]
    [InlineData("server: https://vault.test", "server: https://vault.test\n  address: ::")]
    [InlineData("server: https://vault.test", "server: https://vault.test\n  address: fe80::1%eth0")]
    [InlineData("email: tester@example.test", "email: '@example.test'")]
    [InlineData("email: tester@example.test", "email: 'tester@'")]
    [InlineData("email: tester@example.test", "email: ~")]
    [InlineData("userId: 11111111-1111-4111-8111-111111111111", "userId: 11111111-1111-4111-8111-11111111111A")]
    [InlineData("cipherId: 22222222-2222-4222-8222-222222222222", "cipherId: 22222222222222222222222222222222")]
    [InlineData("attachment:", "attachment: x")]
    [InlineData("attachment:", "attachment: !tagged")]
    [InlineData("apiKeyRef: TEST_API_KEY_REF", "apiKeyRef: two words")]
    [InlineData("clientSecretRef: TEST_CLIENT_SECRET_REF", "clientSecretRef: ~")]
    [InlineData("totpSecretRef: TEST_TOTP_REF", "totpSecretRef: A=B")]
    [InlineData("application:", "application: x")]
    public async Task Invalid_declarations_never_read_a_credential_or_open_a_transport(string source, string invalid)
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var data = RecoveryFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(RecoveryFixture.Declaration);
        var result = await f.Run("authentik", data);
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting("Invalid recovery declaration");
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_with_no_service_a_missing_file_and_an_oversized_file_are_refused()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act, Assert
        var missingFile = await f.Run("authentik", missing: true);
        missingFile.ShouldNotLeakSecrets();
        missingFile.Output.ShouldContain("Invalid recovery declaration.", StringComparison.Ordinal);
        var noSections = await f.Run("authentik", "version: 1\n");
        noSections.ShouldNotLeakSecrets();
        noSections.Output.ShouldContain("Declare at least one service section.", StringComparison.Ordinal);
        var oversized = await f.Run("authentik", "version: 1\n# " + new string('x', 300_000));
        oversized.ShouldNotLeakSecrets();
        oversized.Output.ShouldContain("Invalid recovery declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("Infinity")]
    public async Task An_unusable_timeout_is_refused_before_any_request(string timeout)
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act, Assert
        var run = await f.Run("authentik", timeout: timeout);
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        f.Transports.ShouldBe(0);
        f.SecretReads.ShouldBe(0);
    }

    [Fact]
    public async Task The_real_transport_reports_a_refused_connection_as_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var local = RecoveryFixture.Declaration.Replace("https://vault.test", "https://127.0.0.1:1", StringComparison.Ordinal);

        // Act
        var result = await f.Run("vaultwarden", local, real: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN ");
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }
}
