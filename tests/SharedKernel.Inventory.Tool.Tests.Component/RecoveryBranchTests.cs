using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves each way that the code exchange, the session identity and the vault item can be wrong, one at a time.</summary>
public sealed class RecoveryBranchTests
{
    [Fact]
    public async Task User_info_that_fails_or_names_somebody_else_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.UserInfoStatus = HttpStatusCode.Forbidden;

        // Act, Assert
        var forbidden = await f.Run("authentik");
        forbidden.ShouldNotLeakSecrets();
        forbidden.Output.ShouldContain("FAIL the user-info answer does not name the signed-in identity and the ID token's subject (HTTP 403)", StringComparison.Ordinal);
        f.Authentik.UserInfoStatus = null;
        f.Authentik.UserInfoUser = "someone-else";
        var unnamed = await f.Run("authentik");
        unnamed.ShouldNotLeakSecrets();
        unnamed.Output.ShouldContain("FAIL the user-info answer does not name the signed-in identity", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("""{"access_token":"access-value"}""")]
    [InlineData("""{"id_token":"a.b.c"}""")]
    [InlineData("""{"access_token":"","id_token":"a.b.c"}""")]
    [InlineData("""{"access_token":"x","id_token":""}""")]
    [InlineData("""[1]""")]
    public async Task A_token_answer_without_both_tokens_is_rejected(string body)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.TokenBody = body;

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the token request of client-one issued no access token and ID token (HTTP 200)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_discovery_document_that_is_not_served_or_names_another_token_endpoint_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.DiscoveryStatus = HttpStatusCode.NotFound;

        // Act, Assert
        var first = await f.Run("authentik");
        first.ShouldNotLeakSecrets();
        first.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
        f.Authentik.DiscoveryStatus = HttpStatusCode.OK;
        f.Authentik.TokenEndpoint = "https://auth.test/other/token/";
        var second = await f.Run("authentik");
        second.ShouldNotLeakSecrets();
        second.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
        f.Authentik.TokenEndpoint = "https://auth.test/application/o/token/";
        f.Authentik.Issuer = "http://auth.test/application/o/app-one/";
        var third = await f.Run("authentik");
        third.ShouldNotLeakSecrets();
        third.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
        f.Authentik.Issuer = "https://auth.test:8443/application/o/app-one/";
        var fourth = await f.Run("authentik");
        fourth.ShouldNotLeakSecrets();
        fourth.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
        f.Authentik.Issuer = "not a uri";
        var fifth = await f.Run("authentik");
        fifth.ShouldNotLeakSecrets();
        fifth.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("code=code-value&state=other", "/callback")]
    [InlineData("error=access_denied&state=x", "/callback")]
    [InlineData("state=x", "/callback")]
    [InlineData("code=code-value&state=STATE", "/elsewhere")]
    public async Task An_authorization_that_does_not_end_in_a_code_on_the_registered_callback_is_rejected(string query, string path)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.CallbackQuery = query?.Replace("STATE", "x", StringComparison.Ordinal);
        f.Authentik.CallbackPath = path;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL app-one authorization did not end in a code at the registered callback with the original state");
    }

    [Fact]
    public async Task A_session_whose_identity_cannot_be_read_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.MeStatus = HttpStatusCode.InternalServerError;

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the flow completed but the session identifies ''", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://auth.test/x")]
    [InlineData("https://auth.test:8443/x")]
    [InlineData("https://user@auth.test/x")]
    [InlineData("https://auth.test/x#fragment")]
    public async Task A_target_that_differs_in_scheme_port_credentials_or_fragment_leaves_the_origin(string target)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.FlowRedirect = target;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("UNPROVEN A request would have left the declared origin.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"access_token":null}""")]
    [InlineData("[]")]
    [InlineData("""{"access_token":""}""")]
    public async Task A_vault_sign_in_without_a_token_is_rejected(string body)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.TokenBody = body;

        // Act, Assert
        var outcome = await f.Run("vaultwarden");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the test account's API key was not accepted (HTTP 200)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_item_with_another_ID_or_a_malformed_name_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.ServedId = "44444444-4444-4444-8444-444444444444";

        // Act, Assert
        var first = await f.Run("vaultwarden");
        first.ShouldNotLeakSecrets();
        first.Output.ShouldContain("not the account's own live item", StringComparison.Ordinal);
        f.Vault.ServedId = FakeRecoveryVault.CipherId;
        f.Vault.Name = "plain";
        var second = await f.Run("vaultwarden");
        second.ShouldNotLeakSecrets();
        second.Output.ShouldContain("its name, notes or key is not a well-formed encrypted string", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_attachment_that_is_not_listed_or_has_no_address_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.NoAttachments = true;

        // Act, Assert
        var first = await f.Run("vaultwarden");
        first.ShouldNotLeakSecrets();
        first.Output.ShouldContain("FAIL the declared attachment is not listed exactly once on the item", StringComparison.Ordinal);
        f.Vault.NoAttachments = false;
        f.Vault.AttachmentWithoutUrl = true;
        var second = await f.Run("vaultwarden");
        second.ShouldNotLeakSecrets();
        second.Output.ShouldContain("FAIL the declared attachment is not listed exactly once on the item", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_with_only_a_vault_section_reads_the_vault_and_refuses_the_identity_provider()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var only = RecoveryFixture.Declaration[..RecoveryFixture.Declaration.IndexOf("authentik:", StringComparison.Ordinal)] + RecoveryFixture.Declaration[RecoveryFixture.Declaration.IndexOf("vaultwarden:", StringComparison.Ordinal)..];

        // Assert
        var vaultwarden = await f.Run("vaultwarden", only);
        vaultwarden.ShouldNotLeakSecrets();
        vaultwarden.ExitCode.ShouldBe(0);
        var authentik = await f.Run("authentik", only);
        authentik.ShouldNotLeakSecrets();
        authentik.Output.ShouldContain("The declaration has no authentik section.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"token":7}""")]
    [InlineData("""[1]""")]
    [InlineData("""{"token":""}""")]
    [InlineData("""not json""")]
    public async Task A_single_sign_on_answer_without_a_text_token_is_rejected(string body)
    {
        // Arrange
        using var f = new VaultwardenSmokeFixture();
        f.Vault.SsoBody = body;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("and no token: single sign-on is off or not configured");
    }

    [Fact]
    public async Task A_username_may_use_every_allowed_punctuation_mark_and_an_email_may_be_long_but_not_too_long()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var accepted = RecoveryFixture.Declaration.Replace("username: tester", "username: a-b_c.d@e+f", StringComparison.Ordinal).Replace("email: tester@example.test", $"email: {new string('x', 240)}@example.test", StringComparison.Ordinal);

        // Assert
        var acceptedRun = await f.Run("vaultwarden", accepted);
        acceptedRun.ShouldNotLeakSecrets();
        acceptedRun.Output.ShouldNotContain("Invalid recovery declaration", StringComparison.Ordinal);
        var tooLong = RecoveryFixture.Declaration.Replace("email: tester@example.test", $"email: {new string('x', 250)}@example.test", StringComparison.Ordinal);
        var tooLongRun = await f.Run("vaultwarden", tooLong);
        tooLongRun.ShouldNotLeakSecrets();
        tooLongRun.Output.ShouldContain("Invalid recovery declaration", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("abc")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaag")]
    public async Task A_digest_that_is_not_sixty_four_lower_case_hexadecimal_digits_is_refused(string digest)
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var declaration = System.Text.RegularExpressions.Regex.Replace(RecoveryFixture.Declaration, "sha256: .*", $"sha256: {digest}");

        // Assert
        var outcome = await f.Run("vaultwarden", declaration);
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("attachment.sha256 must be 64 lower-case hexadecimal digits.", StringComparison.Ordinal);
    }

    [Fact]
    public void The_commands_build_with_their_default_operators()
    {
        // Act, Assert
        RecoveryCommandLine.Create().Name.ShouldBe("recovery");
        VaultwardenCommandLine.Create().Name.ShouldBe("vaultwarden");
    }

    [Theory]
    [InlineData("sha256: ", "sha256: A")]
    [InlineData("email: tester@example.test", "email: a@b@example.test")]
    [InlineData("userId: 11111111-1111-4111-8111-111111111111", "userId: 11111111-1111-4111-8111-11111111111")]
    [InlineData("email: tester@example.test", "email: 'te ster@example.test'")]
    [InlineData("email: tester@example.test", "email: 'tester'")]
    [InlineData("username: tester", "username: 'te!ster'")]
    [InlineData("sha256: ", "sha256: g")]
    public async Task More_invalid_vault_declarations_are_refused_before_any_credential_is_read(string source, string invalid)
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var result = await f.Run("vaultwarden", RecoveryFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("Invalid recovery declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
    }
}
