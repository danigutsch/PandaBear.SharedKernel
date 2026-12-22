using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact operator-facing lines and exit codes of every verb, because each line is a verdict that a person acts on.</summary>
public sealed class VaultwardenTranscriptTests
{
    private const string Converged = "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\n";

    [Fact]
    public async Task A_fresh_apply_says_what_it_did_in_order()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(0, "CONVERGED account registered\nCONVERGED organization 'Home' created\nOK collection 'Shared'\nPENDING item 'alpha token': create\nPENDING item 'beta login': create\nCONVERGED every declared item matches after a fresh read\n");
    }

    [Theory]
    [InlineData("plan", 0)]
    [InlineData("apply", 0)]
    [InlineData("verify", 0)]
    public async Task A_converged_vault_reports_ok_everywhere_and_exits_clean(string verb, int exit)
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Writes.Clear();
        var run = await f.Run(verb);
        run.ShouldPrintExactly(exit, Converged);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("plan", 0)]
    [InlineData("verify", 1)]
    public async Task A_missing_account_is_pending_for_a_plan_and_a_failure_for_a_verify(string verb, int exit)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var run = await f.Run(verb);
        run.ShouldPrintExactly(exit, "PENDING account: the server announces other key derivation settings than declared; apply registers the account when it does not exist and stops when it does\n");
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    public async Task Without_registration_a_missing_account_is_a_failure(string verb)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var run = await f.Run(verb, VaultwardenFixture.Declaration.Replace("register: true", "register: false", StringComparison.Ordinal));
        run.ShouldPrintExactly(1, "FAILED the server announces other key derivation settings than declared; nothing derived from the master password was sent\n");
    }

    [Theory]
    [InlineData("plan", true, 0, "PENDING account: sign-in was refused; apply registers the account when it does not exist and stops when it does\n")]
    [InlineData("verify", true, 1, "PENDING account: sign-in was refused; apply registers the account when it does not exist and stops when it does\n")]
    [InlineData("plan", false, 1, "FAILED the server refused the sync account's credential\n")]
    [InlineData("apply", false, 1, "FAILED the server refused the sync account's credential\n")]
    [InlineData("apply", true, 1, "FAILED sign-in was refused and the server declined to register the account: the address is taken with another master password, or registration is closed; not retried\n")]
    public async Task A_refused_credential_is_reported_by_what_the_declaration_allows(string verb, bool register, int exit, string line)
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Variables["MASTER_REF"] = "wrong-secret-value";
        var declaration = register ? VaultwardenFixture.Declaration : VaultwardenFixture.Declaration.Replace("register: true", "register: false", StringComparison.Ordinal);
        var run = await f.Run(verb, declaration);
        run.ShouldPrintExactly(exit, line);
    }

    [Fact]
    public async Task A_new_account_whose_credential_is_then_refused_is_reported_as_a_failure()
    {
        // Arrange
        using var f = new VaultwardenFixture { Server = { RefuseAllSignIns = true } };

        // Act
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(1, "CONVERGED account registered\nFAILED the server refused the new account's credential\n");
    }

    [Fact]
    public async Task An_account_that_is_not_a_member_of_the_organization_is_told_how_to_fix_it()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var closed = VaultwardenFixture.Declaration.Replace("create: true", "create: false", StringComparison.Ordinal);
        const string line = "FAILED the sync account is not a member of organization 'Home'; invite it as a manager with access to all collections and confirm it, then run again\n";
        var applyRun = await f.Run("apply", closed);
        applyRun.ShouldPrintExactly(1, "CONVERGED account registered\n" + line);
        var planRun = await f.Run("plan", closed);
        planRun.ShouldPrintExactly(1, line);
        var secondPlanRun = await f.Run("plan");
        secondPlanRun.ShouldPrintExactly(0, "PENDING organization 'Home': create\n");

        // Act
        var verifyRun = await f.Run("verify");
        verifyRun.ShouldPrintExactly(1, "PENDING organization 'Home': create\n");
    }

    [Fact]
    public async Task A_missing_collection_is_pending_for_a_plan_and_created_by_an_apply()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var other = VaultwardenFixture.Declaration.Replace("collection: Shared", "collection: Other", StringComparison.Ordinal);
        var planRun = await f.Run("plan", other);
        planRun.ShouldPrintExactly(0, "OK organization 'Home'\nPENDING collection 'Other': create\nPENDING item 'alpha token': create\nPENDING item 'beta login': create\n");
        var verified = await f.Run("verify", other);
        verified.ShouldNotLeakSecrets();
        verified.ShouldNotHaveWrittenUnlessApplying();
        verified.ExitCode.ShouldBe(1);
        var applyRun = await f.Run("apply", other);
        applyRun.ShouldPrintExactly(0, "OK organization 'Home'\nCONVERGED collection 'Other' created\nPENDING item 'alpha token': create\nPENDING item 'beta login': create\nCONVERGED every declared item matches after a fresh read\n");
        f.Server.CollectionNames.Count().ShouldBe(2);
    }

    [Fact]
    public async Task A_difference_is_a_pending_update_for_a_plan_a_failure_for_a_verify_and_converges_on_apply()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var changed = VaultwardenFixture.Declaration.Replace("username: svc", "username: svc2", StringComparison.Ordinal);
        var line = "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nPENDING item 'beta login': update username\n";
        var planRun = await f.Run("plan", changed);
        planRun.ShouldPrintExactly(0, line);
        var verifyRun = await f.Run("verify", changed);
        verifyRun.ShouldPrintExactly(1, line);
        var applyRun = await f.Run("apply", changed);
        applyRun.ShouldPrintExactly(0, line + "CONVERGED every declared item matches after a fresh read\n");
        var secondVerifyRun = await f.Run("verify", changed);
        secondVerifyRun.ShouldPrintExactly(0, Converged);
    }

    [Fact]
    public async Task An_item_of_the_other_type_is_replaced_and_an_undeclared_item_is_only_mentioned()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Remove(static cipher => cipher["type"]!.GetValue<int>() == 2);
        f.Seed("alpha token", 1);
        f.Seed("stray", 2);
        var line = "OK organization 'Home'\nOK collection 'Shared'\nPENDING item 'alpha token': replace, because its type differs; the old item moves to the trash\nOK item 'beta login'\nNOTE undeclared item 'stray' is in the collection and left alone\n";
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(0, line);
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(0, line + "CONVERGED every declared item matches after a fresh read\n");
        f.Server.Writes.ShouldContain("PUT api/ciphers/" + f.Server.Ciphers.First(static cipher => cipher["deletedDate"] is not null)["id"]!.GetValue<string>() + "/delete-admin");
    }

    [Fact]
    public async Task A_write_that_the_server_does_not_keep_is_reported_with_the_count_that_still_differ()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var declaration = VaultwardenFixture.Declaration.Replace("username: svc", "username: svc, notes: declared", StringComparison.Ordinal);
        var applied = await f.Run("apply", declaration);

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        var reads = 0;
        f.Rewrite = (path, body) =>
        {
            if (path == "api/ciphers/organization-details" && ++reads > 1)
            {
                foreach (var cipher in body!["data"]!.AsArray().OfType<JsonObject>())
                {
                    VaultwardenAnswers.Differ(cipher, "notes", key);
                }
            }

            return body;
        };
        f.Server.Remove(static cipher => cipher["type"]!.GetValue<int>() == 1);
        var result = await f.Run("apply", declaration);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldEndWith("FAILED 1 declared item(s) still differ after a fresh read\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_error_a_transport_fault_and_a_malformed_answer_each_stop_with_their_own_line()
    {
        // Arrange
        using var f = new VaultwardenFixture { Failure = System.Net.HttpStatusCode.InternalServerError };
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(2, "The server did not answer as expected (status 500); stopped without further changes.\n");
        f.Failure = null;
        f.Fault = new HttpRequestException("down");
        var secondPlanRun = await f.Run("plan");
        secondPlanRun.ShouldPrintExactly(2, "The server did not answer as expected (status 0); stopped without further changes.\n");
        f.Fault = new TimeoutException();
        var thirdPlanRun = await f.Run("plan");
        thirdPlanRun.ShouldPrintExactly(2, "The server did not confirm the declared state.\n");
        f.Fault = null;

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) => path == "api/sync" ? VaultwardenAnswers.Corrupt("no-profile-id", body) : body;
        var fourthPlanRun = await f.Run("plan");
        fourthPlanRun.ShouldPrintExactly(2, "The server did not confirm the declared state: The server's profile holds no account id.\n");
    }

    [Fact]
    public async Task A_private_key_of_the_wrong_size_stops_with_a_cryptographic_verdict()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Rewrite = (path, body) =>
        {
            if (path == "identity/connect/token")
            {
                using var user = f.UserKey();
                using var small = System.Security.Cryptography.RSA.Create(1024);
                body!["PrivateKey"] = Cryptography.BitwardenEncString.Encrypt(small.ExportPkcs8PrivateKey(), user);
            }

            return body;
        };

        // Act
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(2, "CONVERGED account registered\nA cryptographic check failed; stopped without further changes.\n");
    }
}
