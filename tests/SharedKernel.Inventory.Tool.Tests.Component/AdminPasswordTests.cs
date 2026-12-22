namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the idempotent, refusing and self-proving contract of the administrator password change.</summary>
public sealed class AdminPasswordTests
{
    [Fact]
    public async Task Apply_changes_the_old_value_to_the_desired_one_and_proves_both_directions()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("no longer does", StringComparison.Ordinal);
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Desired);
        fixture.Server.Requests.Where(request => request.Path == "user/changePassword").ShouldHaveSingleItem().Form["pass"].ShouldBe(AdminPasswordFixture.Old);
        fixture.Server.Requests.Select(request => request.Path).ShouldBe(["user/login", "user/login", "user/changePassword", "user/logout", "user/login", "user/logout", "user/login"]);
        fixture.Server.OpenSessions.ShouldBe(0);
        fixture.Server.Refused.ShouldBe(2);
    }

    [Fact]
    public async Task A_second_apply_after_the_change_is_a_no_op_that_sends_no_change()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        var applyRun = await fixture.Run("apply");
        applyRun.ShouldNotLeakSecrets();
        fixture.Server.Requests.Clear();

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("nothing was changed", StringComparison.Ordinal);
        fixture.Server.Requests.Select(request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    [Fact]
    public async Task The_next_previous_value_is_tried_when_the_first_does_not_authenticate()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Older);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Desired);
    }

    [Fact]
    public async Task When_neither_the_desired_nor_a_previous_value_authenticates_the_run_refuses_and_changes_nothing()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture("fixture-unknown-secret");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("REFUSED", StringComparison.Ordinal);
        fixture.Server.Password.ShouldBe("fixture-unknown-secret");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("user/changePassword");
        fixture.Server.Refused.ShouldBe(3);
    }

    [Fact]
    public async Task An_unset_previous_reference_leaves_no_candidate_and_the_run_refuses()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Environment["TECHNITIUM_OLD_PASSWORD"] = null;
        fixture.Environment["TECHNITIUM_OLDER_PASSWORD"] = AdminPasswordFixture.Desired;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Requests.Count(request => request.Path == "user/login").ShouldBe(1);
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Old);
    }

    [Fact]
    public async Task An_empty_previous_value_and_one_equal_to_the_desired_value_are_never_tried()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Environment["TECHNITIUM_OLD_PASSWORD"] = "";
        fixture.Environment["TECHNITIUM_OLDER_PASSWORD"] = AdminPasswordFixture.Desired;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Requests.Count(request => request.Path == "user/login").ShouldBe(1);
    }

    [Fact]
    public async Task An_unset_desired_reference_fails_before_any_request()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Environment["TECHNITIUM_NEW_PASSWORD"] = "";

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_the_server_rejects_fails_and_reports_no_native_text()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.RejectChange = true;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Old);
    }

    [Fact]
    public async Task A_change_that_is_acknowledged_but_not_taken_fails_the_proof_of_the_new_value()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.IgnoreChange = true;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("does not log in", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_replaced_value_that_still_authenticates_fails_the_proof()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.KeepOldWorking = true;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("still authenticates", StringComparison.Ordinal);
        fixture.Server.OpenSessions.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_logout_does_not_fail_a_completed_change()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.Faults.Add("user/logout");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Desired);
    }

    [Theory]
    [InlineData("user/login")]
    [InlineData("user/changePassword")]
    public async Task A_transport_fault_fails_without_native_text(string path)
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.Faults.Add(path);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldNotContain("private transport failure", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"status":"unexpected"}""")]
    [InlineData("""{"status":"ok"}""")]
    [InlineData("not json")]
    [InlineData("""[1]""")]
    public async Task An_unrecognised_login_answer_is_neither_acceptance_nor_refusal(string body)
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Server.LoginBody = body;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("user/changePassword");
    }

    [Fact]
    public async Task Verify_succeeds_only_when_the_desired_value_authenticates_and_changes_nothing()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Desired);
        var accepted = await fixture.Run("verify");
        accepted.ShouldNotLeakSecrets();
        fixture.Server.Password = AdminPasswordFixture.Old;

        // Act
        var refused = await fixture.Run("verify");

        // Assert
        refused.ShouldNotLeakSecrets();
        accepted.ShouldSucceed();
        refused.ExitCode.ShouldBe(1);
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("user/changePassword");
        fixture.Server.Password.ShouldBe(AdminPasswordFixture.Old);
    }

    [Theory]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: []")]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: [A_ONE, B_TWO, C_THREE]")]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: [TECHNITIUM_NEW_PASSWORD]")]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: [A_ONE, A_ONE]")]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: [not a name]")]
    [InlineData("previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]", "previous: x")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("passwordRef: TECHNITIUM_NEW_PASSWORD", "password: literal-value")]
    public async Task An_invalid_declaration_is_refused_before_any_credential_or_request(string original, string replacement)
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);

        // Act
        var declaration = AdminPasswordFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal);

        // Assert
        declaration.ShouldNotBe(AdminPasswordFixture.Declaration);

        var result = await fixture.Run("apply", declaration);
        result.ShouldNotLeakSecrets();

        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Invalid Technitium administrator password declaration", StringComparison.Ordinal);
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
