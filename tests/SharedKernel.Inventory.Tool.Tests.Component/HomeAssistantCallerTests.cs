namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each Home Assistant command signs in with the declared account of its role and refuses an account whose privilege does not fit, before any change.</summary>
public sealed class HomeAssistantCallerTests
{
    [Fact]
    public async Task Accounts_plan_signs_in_as_the_administrator_and_not_as_the_owner()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act, Assert
        var planned = await f.Run("accounts", "plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.ExitCode.ShouldBe(0);

        f.SecretReads.ShouldContain("ADMIN_CREDENTIAL");
        f.SecretReads.ShouldNotContain("OWNER_CREDENTIAL");
    }

    [Fact]
    public async Task Accounts_apply_signs_in_as_the_administrator_because_an_administrator_may_create_credentials()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act, Assert
        var applied = await f.Run("accounts", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);

        f.SecretReads.ShouldContain("ADMIN_CREDENTIAL");
        f.SecretReads.ShouldNotContain("OWNER_CREDENTIAL");
    }

    [Fact]
    public async Task Accounts_apply_with_reset_password_signs_in_as_the_owner_because_only_the_owner_may_change_a_password()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act, Assert
        var applied = await f.Run("accounts", "apply", reset: true);
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);

        f.SecretReads.ShouldContain("OWNER_CREDENTIAL");
        f.SecretReads.ShouldNotContain("ADMIN_CREDENTIAL");
    }

    [Fact]
    public async Task Accounts_plan_refuses_an_administrator_who_is_the_owner()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("second-owner", "second-secret", owner: true).Name = "Declared administrator";
        f.Secrets["ADMIN_CREDENTIAL"] = "second-secret";

        // Act
        var run = await f.Run("accounts", "plan", f.Declaration().Replace($"username: {FakeHomeAssistant.AdministratorLogin}", "username: second-owner", StringComparison.Ordinal));
        var (code, output) = run;

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldHaveRevokedEveryGrant();
        code.ShouldBe(2);
        output.ShouldContain("Refused: Home Assistant account 'second-owner' is the owner, but this command needs only an administrator.", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Accounts_plan_refuses_an_administrator_who_is_not_one()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("ordinary", "ordinary-secret", admin: false).Name = "Declared administrator";
        f.Secrets["ADMIN_CREDENTIAL"] = "ordinary-secret";

        // Act
        var run = await f.Run("accounts", "plan", f.Declaration().Replace($"username: {FakeHomeAssistant.AdministratorLogin}", "username: ordinary", StringComparison.Ordinal));
        var (code, output) = run;

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldHaveRevokedEveryGrant();
        code.ShouldBe(2);
        output.ShouldContain("Refused: Home Assistant account 'ordinary' is not an administrator, which this command needs.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Accounts_apply_with_reset_password_refuses_an_owner_who_is_not_the_owner()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("plain", "plain-secret", admin: true).Name = "Declared site owner";
        f.Secrets["OWNER_CREDENTIAL"] = "plain-secret";

        // Act
        var run = await f.Run("accounts", "apply", f.Declaration().Replace($"username: {FakeHomeAssistant.OwnerLogin}", "username: plain", StringComparison.Ordinal), reset: true);
        var (code, output) = run;

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldHaveRevokedEveryGrant();
        code.ShouldBe(2);
        output.ShouldContain("Refused: Home Assistant account 'plain' is not the owner, but this command resets passwords, which only the owner may do.", StringComparison.Ordinal);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_that_belongs_to_another_user_than_the_declared_name_is_refused()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Users.First(static user => user.Username == FakeHomeAssistant.AdministratorLogin).Name = "Someone else";

        // Act
        var run = await f.Run("accounts", "plan");
        var (code, output) = run;

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldHaveRevokedEveryGrant();
        code.ShouldBe(2);
        output.ShouldContain($"Refused: the Home Assistant token for account '{FakeHomeAssistant.AdministratorLogin}' belongs to a user named 'Someone else', but the declaration names 'Declared administrator'.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Camera_plan_uses_the_reader_and_apply_uses_the_administrator()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act, Assert
        var planned = await f.Run("camera", "plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.ExitCode.ShouldBe(0);
        f.SecretReads.ShouldContain("READER_CREDENTIAL");
        f.SecretReads.ShouldNotContain("ADMIN_CREDENTIAL");
        f.SecretReads.Clear();
        var applied = await f.Run("camera", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldHaveRevokedEveryGrant();
        applied.ExitCode.ShouldBe(0);
        f.SecretReads.ShouldContain("ADMIN_CREDENTIAL");
        f.SecretReads.ShouldNotContain("READER_CREDENTIAL");
    }

    [Fact]
    public async Task Camera_plan_refuses_a_reader_with_administrator_rights()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("elevated", "elevated-secret", admin: true).Name = "Declared reader";
        f.Secrets["READER_CREDENTIAL"] = "elevated-secret";

        // Act
        var run = await f.Run("camera", "plan", f.Declaration().Replace($"username: {FakeHomeAssistant.ReaderLogin}", "username: elevated", StringComparison.Ordinal));
        var (code, output) = run;

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldHaveRevokedEveryGrant();
        code.ShouldBe(2);
        output.ShouldContain("Refused: Home Assistant account 'elevated' is an administrator, but this command only reads and needs an ordinary account.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_needs_an_undeclared_administrator_fails_before_any_change()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var declaration = f.Declaration().Replace("administrator:\n  username: operations\n  name: Declared administrator\n  passwordRef: ADMIN_CREDENTIAL\n", string.Empty, StringComparison.Ordinal);
        var planned = await f.Run("accounts", "plan", declaration);

        // Assert
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.ExitCode.ShouldBe(2);

        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"name":"N","is_owner":true,"is_admin":true}""", "Owner", null)]
    [InlineData("""{"name":"N","is_owner":false,"is_admin":true}""", "Administrator", null)]
    [InlineData("""{"name":"N","is_owner":false,"is_admin":false}""", "Reader", null)]
    [InlineData("""{"name":"N","is_owner":false,"is_admin":true}""", "Owner", "is not the owner")]
    [InlineData("""{"name":"N","is_owner":true,"is_admin":true}""", "Administrator", "is the owner")]
    [InlineData("""{"name":"N","is_owner":false,"is_admin":false}""", "Administrator", "is not an administrator")]
    [InlineData("""{"name":"N","is_owner":true,"is_admin":true}""", "Reader", "is the owner")]
    [InlineData("""{"name":"N","is_owner":false,"is_admin":true}""", "Reader", "is an administrator")]
    [InlineData("""{"name":"X","is_owner":true,"is_admin":true}""", "Owner", "belongs to a user named 'X'")]
    public void The_refusal_fits_the_role(string user, string roleName, string? fragment)
    {
        // Act
        var refusal = HomeAssistantCaller.Refusal(System.Text.Json.Nodes.JsonNode.Parse(user), new("acct", "N", "REF"), Enum.Parse<HomeAssistantRole>(roleName));

        // Assert
        if (fragment is null)
        {
            refusal.ShouldBeNull();
        }
        else
        {
            refusal.ShouldNotBeNull().ShouldContain(fragment, StringComparison.Ordinal);
            refusal.ShouldContain("'acct'", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("""{"is_owner":true,"is_admin":true}""")]
    [InlineData("""{"name":"N","is_admin":true}""")]
    [InlineData("""{"name":"N","is_owner":true}""")]
    [InlineData("""{"name":5,"is_owner":true,"is_admin":true}""")]
    [InlineData("[]")]
    public void An_answer_without_the_account_is_an_error_not_a_pass(string user)
    {
        // Act
        Action read = () => HomeAssistantCaller.Refusal(System.Text.Json.Nodes.JsonNode.Parse(user), new("acct", "N", "REF"), HomeAssistantRole.Owner);

        // Assert
        read.ShouldThrow<InvalidDataException>();
    }
}
