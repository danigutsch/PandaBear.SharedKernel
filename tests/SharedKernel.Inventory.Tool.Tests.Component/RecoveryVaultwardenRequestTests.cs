namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the exact requests of the vault recovery check: the API-key sign-in, that nothing but the declared origin is requested, and the text of each verdict.</summary>
public sealed class RecoveryVaultwardenRequestTests
{
    [Fact]
    public async Task The_healthy_run_prints_exactly_these_verdicts()
    {
        using var f = new RecoveryFixture();
        var result = await f.Run("vaultwarden");
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd()).ToArray().ShouldBe([
            "OK the test account signed in and is the declared account",
            "OK the declared vault item exists and its name and notes are well-formed encrypted strings (nothing was decrypted)",
            "OK the declared attachment is served, and its encrypted bytes have the recorded digest"]);
    }

    [Fact]
    public async Task The_sign_in_is_one_form_post_with_the_API_key_and_every_later_read_carries_the_bearer_token_to_the_declared_origin_only()
    {
        using var f = new RecoveryFixture();
        await f.Run("vaultwarden");
        var captured = f.Vault.Captured;
        var login = captured[0];
        (login.Method, login.Uri.AbsoluteUri).ShouldBe(("POST", "https://vault.test/identity/connect/token"));
        login.Header("Content-Type").ShouldBe("application/x-www-form-urlencoded");
        login.Header("Cookie").ShouldBeNull();
        login.Form().OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ToArray().ShouldBe([
            "client_id=user." + FakeRecoveryVault.UserId, "client_secret=" + FakeRecoveryVault.ApiKey, "deviceIdentifier=inventory-recovery-verification", "deviceName=inventory-recovery-verification",
            "deviceType=21", "grant_type=client_credentials", "scope=api"]);
        captured.Skip(1).Select(static request => $"{request.Method} {request.Uri.AbsoluteUri}").ToArray().ShouldBe([
            "GET https://vault.test/api/accounts/profile",
            $"GET https://vault.test/api/ciphers/{FakeRecoveryVault.CipherId}",
            $"GET https://vault.test/attachments/{FakeRecoveryVault.CipherId}/{FakeRecoveryVault.AttachmentId}?token=signed-value"]);
        captured.Skip(1).Where(static request => request.Header("Authorization") != "Bearer access-value").ToArray().ShouldBeEmpty();
        captured.Skip(1).Where(static request => request.Header("Accept") != "application/json").ToArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_key_is_tried_exactly_once_and_nothing_else_is_requested()
    {
        using var f = new RecoveryFixture();
        f.Secrets["TEST_API_KEY_REF"] = "wrong-key";
        var result = await f.Run("vaultwarden");
        result.ExitCode.ShouldBe(1);
        result.Output.Trim().ShouldBe("FAIL REJECTED: the test account's API key was not accepted (HTTP 400)");
        f.Vault.Captured.ShouldHaveSingleItem();
        f.Vault.Failures.ShouldBe(1);
    }

    [Theory]
    [InlineData("https://other.test")]
    [InlineData("https://vault.test:8443")]
    [InlineData("http://vault.test")]
    public async Task An_attachment_address_on_another_origin_is_read_from_the_declared_origin_only(string listedOrigin)
    {
        using var f = new RecoveryFixture();
        f.Vault.AttachmentOrigin = listedOrigin;
        var result = await f.Run("vaultwarden");
        result.ExitCode.ShouldBe(0, result.Output);
        f.Vault.Captured.Where(static request => request.Uri.Host != "vault.test" || request.Uri.Port != 443 || request.Uri.Scheme != "https").ToArray().ShouldBeEmpty();
        f.Vault.Captured[^1].Uri.AbsoluteUri.ShouldBe($"https://vault.test/attachments/{FakeRecoveryVault.CipherId}/{FakeRecoveryVault.AttachmentId}?token=signed-value");
    }

    [Fact]
    public async Task A_relative_attachment_address_is_read_as_it_is_listed()
    {
        using var f = new RecoveryFixture();
        f.Vault.AttachmentOrigin = string.Empty;
        var result = await f.Run("vaultwarden");
        result.ExitCode.ShouldBe(0, result.Output);
        f.Vault.Captured[^1].Uri.AbsoluteUri.ShouldBe($"https://vault.test/attachments/{FakeRecoveryVault.CipherId}/{FakeRecoveryVault.AttachmentId}?token=signed-value");
    }

    [Fact]
    public async Task An_attachment_address_that_is_not_its_own_download_path_is_not_requested()
    {
        using var f = new RecoveryFixture();
        f.Vault.AttachmentPath = "/api/ciphers/other";
        var result = await f.Run("vaultwarden");
        result.Output.ShouldContain("FAIL REJECTED: the declared attachment is listed with an address that is not its own download path", StringComparison.Ordinal);
        f.Vault.Captured.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_profile_of_another_account_is_rejected_after_the_key_was_accepted_and_the_email_is_compared_without_case()
    {
        using var f = new RecoveryFixture();
        f.Vault.Email = "TESTER@EXAMPLE.TEST";
        (await f.Run("vaultwarden")).ExitCode.ShouldBe(0);
        f.Vault.Email = "other@example.test";
        var result = await f.Run("vaultwarden");
        result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd()).ToArray().ShouldBe([
            "OK the test account's API key was accepted",
            "FAIL REJECTED: the signed-in profile is not the declared account (HTTP 200)"]);
    }

    [Fact]
    public async Task A_vault_answer_of_the_wrong_shape_is_unproven_with_this_text()
    {
        using var f = new RecoveryFixture();
        f.Vault.ProfileEmailIsNumber = true;
        var result = await f.Run("vaultwarden");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: an answer did not have the shape that a vault answer must have\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_vault_that_goes_silent_at_any_point_is_never_rejected_and_never_passes_afterwards()
    {
        int total;
        using (var healthy = new RecoveryFixture())
        {
            await healthy.Run("vaultwarden");
            total = healthy.Vault.Requests.Count;
        }

        for (var silentFrom = 1; silentFrom < total; silentFrom++)
        {
            using var f = new RecoveryFixture();
            f.Vault.DownAfter = silentFrom;
            var result = await f.Run("vaultwarden");
            result.ExitCode.ShouldBe(1, $"silent from request {silentFrom + 1}: {result.Output}");
            result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static line => line.StartsWith("FAIL", StringComparison.Ordinal)).All(static line => line.StartsWith("FAIL UNPROVEN", StringComparison.Ordinal)).ShouldBeTrue($"silent from request {silentFrom + 1}: {result.Output}");
        }
    }

    [Fact]
    public async Task A_missing_item_is_rejected_by_status()
    {
        using var f = new RecoveryFixture();
        f.Vault.ItemMissing = true;
        (await f.Run("vaultwarden")).Output.ShouldContain("FAIL REJECTED: the declared vault item is not served (HTTP 404)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listed_address_that_would_leave_the_origin_is_unproven_and_is_not_requested()
    {
        using var f = new RecoveryFixture();
        f.Vault.AttachmentOrigin = string.Empty;
        f.Vault.AttachmentPath = $"/attachments/{FakeRecoveryVault.CipherId}/{FakeRecoveryVault.AttachmentId}#x";
        var result = await f.Run("vaultwarden");
        result.Output.ShouldContain("FAIL UNPROVEN: A request would have left the declared origin.\n", StringComparison.Ordinal);
        f.Vault.Captured.Count.ShouldBe(3);
    }
}
