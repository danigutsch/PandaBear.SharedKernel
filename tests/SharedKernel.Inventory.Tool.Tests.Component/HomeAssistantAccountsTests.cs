namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that personal accounts derive from the declaration, keep passwords stable and never touch the owner or undeclared accounts.</summary>
public sealed class HomeAssistantAccountsTests
{
    [Fact]
    public async Task Plan_lists_every_pending_person_and_changes_nothing()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("accounts", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("create: alex", StringComparison.Ordinal);
        result.Output.ShouldContain("create: blake", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBeEmpty();
        f.SecretReads.ShouldBe(["ADMIN_CREDENTIAL"]);
    }

    [Fact]
    public async Task Verify_fails_on_drift_and_succeeds_when_in_step()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act, Assert
        var unapplied = await f.Run("accounts", "verify");
        unapplied.ShouldNotLeakSecrets();
        unapplied.ShouldHaveRevokedEveryGrant();
        unapplied.ExitCode.ShouldBe(1);
        var applied = await f.Run("accounts", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);
        var settled = await f.Run("accounts", "verify");
        settled.ShouldNotLeakSecrets();
        settled.ShouldHaveRevokedEveryGrant();
        settled.ExitCode.ShouldBe(0, settled.Output);
        settled.Output.ShouldContain("No changes.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_creates_administrators_with_the_declared_password_and_confirms_them_by_login()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("accounts", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Accounts verified.", StringComparison.Ordinal);
        f.Appliance.Login("alex", HomeAssistantApplianceFixture.AlexPassword).ShouldNotBeNull().Groups.ShouldBe(["system-admin"]);
        f.Appliance.Login("blake", HomeAssistantApplianceFixture.BlakePassword).ShouldNotBeNull().Name.ShouldBe("Blake Example");
        f.Appliance.Grants.Count(static grant => grant.User.Username == "alex").ShouldBe(1);
        var planned = await f.Run("accounts", "plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.Output.ShouldContain("No changes.", StringComparison.Ordinal);
        f.Appliance.Writes.Count(static type => type == "config/auth/create").ShouldBe(2);
    }

    [Fact]
    public async Task A_changed_password_survives_until_the_reset_option_forces_the_declared_one()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("alex", "chosen-by-the-person");
        f.Appliance.Add("blake", HomeAssistantApplianceFixture.BlakePassword);

        // Act
        var kept = await f.Run("accounts", "apply");

        // Assert
        kept.ShouldNotLeakSecrets();
        kept.ShouldHaveRevokedEveryGrant();
        kept.ExitCode.ShouldBe(0, kept.Output);
        f.Appliance.Login("alex", "chosen-by-the-person").ShouldNotBeNull();
        f.Appliance.Writes.ShouldBeEmpty();
        var verification = await f.Run("accounts", "verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldHaveRevokedEveryGrant();
        verification.ExitCode.ShouldBe(0);

        var resetVerification = await f.Run("accounts", "verify", reset: true);
        resetVerification.ShouldNotLeakSecrets();
        resetVerification.ShouldHaveRevokedEveryGrant();
        resetVerification.ExitCode.ShouldBe(1);
        var forced = await f.Run("accounts", "apply", reset: true);
        forced.ShouldNotLeakSecrets();
        forced.ShouldHaveRevokedEveryGrant();
        forced.ExitCode.ShouldBe(0, forced.Output);
        f.Appliance.Login("alex", "chosen-by-the-person").ShouldBeNull();
        f.Appliance.Login("alex", HomeAssistantApplianceFixture.AlexPassword).ShouldNotBeNull();
        f.Appliance.Writes.ShouldBe(["config/auth_provider/homeassistant/admin_change_password", "config/auth_provider/homeassistant/admin_change_password"]);
    }

    [Fact]
    public async Task An_existing_person_without_the_administrator_group_is_promoted_without_a_password_change()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("alex", "chosen-by-the-person", admin: false);
        f.Appliance.Add("blake", HomeAssistantApplianceFixture.BlakePassword);

        // Act
        var result = await f.Run("accounts", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("promote: alex", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBe(["config/auth/update"]);
        f.Appliance.Login("alex", "chosen-by-the-person").ShouldNotBeNull().Groups.ShouldBe(["system-admin"]);
    }

    [Fact]
    public async Task Undeclared_accounts_are_reported_and_survive_while_the_owner_is_untouched()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("guest", "guest-secret");
        f.Appliance.Add("homeassistant-system", "unused", system: true);

        // Act
        var result = await f.Run("accounts", "apply", reset: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("undeclared: guest", StringComparison.Ordinal);
        result.Output.ShouldNotContain("undeclared: emergency", StringComparison.Ordinal);
        result.Output.ShouldNotContain("homeassistant-system", StringComparison.Ordinal);
        f.Appliance.Login("guest", "guest-secret").ShouldNotBeNull();
        f.Appliance.Login(FakeHomeAssistant.OwnerLogin, FakeHomeAssistant.OwnerPassword).ShouldNotBeNull().Groups.ShouldBe(["system-admin"]);
        f.Appliance.Commands.ShouldNotContain("config/auth/delete");
    }

    [Theory]
    [InlineData("plan", 0)]
    [InlineData("verify", 1)]
    [InlineData("apply", 2)]
    public async Task A_declared_login_that_is_the_owner_is_refused_without_any_change(string verb, int expected)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("alex", "owner-person", owner: true);

        // Act
        var result = await f.Run("accounts", verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(expected, result.Output);
        result.Output.ShouldContain("refuse-owner: alex", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_refuses_the_whole_plan_when_a_later_person_is_the_owner()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("blake", "owner-person", owner: true);

        // Act
        var result = await f.Run("accounts", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("refuse-owner: blake", StringComparison.Ordinal);
        result.Output.ShouldContain("A declared login is the permanent owner. Nothing was changed.", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBeEmpty();
        f.Appliance.Login("alex", HomeAssistantApplianceFixture.AlexPassword).ShouldBeNull();
    }

    [Fact]
    public async Task A_promotion_that_is_acknowledged_but_ineffective_fails_the_independent_readback()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("alex", "chosen-by-the-person", admin: false);
        f.Appliance.Add("blake", HomeAssistantApplianceFixture.BlakePassword);
        f.Appliance.IgnoreWrites = true;

        // Act
        var result = await f.Run("accounts", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1, result.Output);
        f.Appliance.Login("alex", "chosen-by-the-person").ShouldNotBeNull().Groups.ShouldNotContain("system-admin");
    }

    [Fact]
    public async Task A_wrong_owner_credential_fails_before_any_change()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets["OWNER_CREDENTIAL"] = "wrong-owner-secret";

        // Act
        var result = await f.Run("accounts", "apply", reset: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldNotContain("wrong-owner-secret", StringComparison.Ordinal);
        f.Appliance.Commands.ShouldBeEmpty();
        f.Appliance.Users.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_missing_person_credential_stops_before_the_first_write()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets.Remove("PERSON_BLAKE");

        // Act, Assert
        var refused = await f.Run("accounts", "apply");
        refused.ShouldNotLeakSecrets();
        refused.ShouldHaveRevokedEveryGrant();
        refused.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBeEmpty();
        f.Appliance.Commands.ShouldNotBeEmpty();
        f.Appliance.Users.Count.ShouldBe(3);
        f.Appliance.Commands.Clear();
        f.Secrets.Remove("ADMIN_CREDENTIAL");
        var refusedAgain = await f.Run("accounts", "apply");
        refusedAgain.ShouldNotLeakSecrets();
        refusedAgain.ShouldHaveRevokedEveryGrant();
        refusedAgain.ExitCode.ShouldBe(2);
        f.Appliance.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Writes_that_are_acknowledged_but_ineffective_fail_the_independent_readback()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.IgnoreWrites = true;

        // Act, Assert
        var partial = await f.Run("accounts", "apply");
        partial.ShouldNotLeakSecrets();
        partial.ShouldHaveRevokedEveryGrant();
        partial.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_password_the_appliance_does_not_accept_fails_the_independent_login()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("alex", "chosen-by-the-person");
        f.Appliance.Add("blake", "chosen-by-the-person");
        f.Appliance.Refused.Add("config/auth_provider/homeassistant/admin_change_password");

        // Act, Assert
        var resetApply = await f.Run("accounts", "apply", reset: true);
        resetApply.ShouldNotLeakSecrets();
        resetApply.ShouldHaveRevokedEveryGrant();
        resetApply.ExitCode.ShouldBe(2);
        f.Appliance.Login("alex", HomeAssistantApplianceFixture.AlexPassword).ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_credential_removes_the_account_created_a_moment_earlier(bool removable)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Refused.Add("config/auth_provider/homeassistant/create");
        if (!removable)
        { f.Appliance.Refused.Add("config/auth/delete"); }

        // Act
        var result = await f.Run("accounts", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        result.Output.Contains("could not be removed", StringComparison.Ordinal).ShouldBe(!removable);
        f.Appliance.Users.Count.ShouldBe(removable ? 3 : 4);
        f.Appliance.Writes.Count(static type => type == "config/auth/create").ShouldBe(1);
    }

    [Fact]
    public async Task A_refused_listing_or_a_non_owner_session_changes_nothing()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Refused.Add("config/auth/list");

        // Act, Assert
        var refused = await f.Run("accounts", "apply");
        refused.ShouldNotLeakSecrets();
        refused.ShouldHaveRevokedEveryGrant();
        refused.ExitCode.ShouldBe(2);
        f.Appliance.Refused.Clear();
        f.Appliance.Refused.Add("auth/current_user");
        var refusedAgain = await f.Run("accounts", "apply");
        refusedAgain.ShouldNotLeakSecrets();
        refusedAgain.ShouldHaveRevokedEveryGrant();
        refusedAgain.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_grant_that_the_appliance_declines_to_revoke_fails_an_otherwise_clean_run()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.RefuseRevocation = true;

        // Act
        var result = await f.Run("accounts", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Outstanding.ShouldNotBeEmpty();
    }
}
