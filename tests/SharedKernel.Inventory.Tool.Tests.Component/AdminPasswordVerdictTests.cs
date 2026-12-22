namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact verdict lines, streams and request forms of the administrator password commands.</summary>
public sealed class AdminPasswordVerdictTests
{
    [Fact]
    public async Task Apply_with_the_desired_password_live_prints_the_no_change_verdict_on_the_output_stream()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Desired);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldBe("OK The desired password already authenticates; nothing was changed.\n");
        result.Error.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Verify_with_the_desired_password_live_prints_the_authenticates_verdict()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Desired);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldBe("OK The desired password authenticates.\n");
        result.Error.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Verify_with_another_password_live_fails_on_the_error_stream_and_changes_nothing()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe("FAIL The desired password does not authenticate.\n");
        fixture.Server.Requests.Select(static request => request.Path).ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task Apply_with_an_unknown_live_password_is_refused_with_exit_code_two()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture("fixture-unknown-secret");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe("REFUSED Neither the desired nor a previous password authenticates, so the live credential is unknown. Nothing was changed and no further value was tried.\n");
    }

    [Fact]
    public async Task A_changed_password_prints_the_full_proof_verdict()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldBe("OK The password was changed; the desired value logs in and the replaced value no longer does.\n");
        result.Error.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Logins_carry_the_user_and_password_without_a_bearer_and_the_change_and_logouts_carry_the_session_only()
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);

        var applyRun = await fixture.Run("apply");
        applyRun.ShouldNotLeakSecrets();

        // Act
        var logins = fixture.Server.Requests.Where(static request => request.Path == "user/login").ToList();

        // Assert
        logins.Where(static request => !(request.Bearer == null && request.Form["includeInfo"] == "false" && request.Form.Count == 3 && request.Form["user"] == "admin")).ShouldBeEmpty();
        logins.Select(static request => request.Form["pass"]).ShouldBe([AdminPasswordFixture.Desired, AdminPasswordFixture.Old, AdminPasswordFixture.Desired, AdminPasswordFixture.Old]);
        var change = fixture.Server.Requests.Where(static request => request.Path == "user/changePassword").ShouldHaveSingleItem();
        change.Form.Count.ShouldBe(2);
        change.Form["pass"].ShouldBe(AdminPasswordFixture.Old);
        change.Form["newPass"].ShouldBe(AdminPasswordFixture.Desired);
        change.Bearer.ShouldNotBeNull();
        fixture.Server.Requests.Where(static request => request.Path == "user/logout" && !(request.Bearer != null && request.Form.Count == 0)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("verify", "Require that the declared password authenticates; nothing is changed.")]
    [InlineData("apply", "Change the password from a previous value to the declared one, then prove it.")]
    public async Task Help_describes_each_command_and_the_site_option(string verb, string description)
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Desired);

        // Act
        var help = await fixture.Help(verb);

        // Assert
        help.ShouldContain(description, StringComparison.Ordinal);
        help.ShouldContain("Private versioned administrator password declaration.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("apply")]
    public async Task The_site_option_is_required(string verb)
    {
        // Arrange
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Desired);

        // Act
        var result = await fixture.Missing(verb);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("--site", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
