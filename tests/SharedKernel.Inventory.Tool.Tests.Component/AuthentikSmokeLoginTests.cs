namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the break-glass password goes through the real flow, that a refusal is named, and that no session outlives the check.</summary>
public sealed class AuthentikSmokeLoginTests
{
    [Fact]
    public async Task A_wrong_password_is_rejected_at_the_password_stage_without_a_session_and_the_right_one_passes_again()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Secrets["BREAK_GLASS_REF"] = "wrong-secret";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL authentik refused the akadmin credential in the flow (password stage)", StringComparison.Ordinal);
        f.Server.Sessions.ShouldBe(0);
        f.Secrets["BREAK_GLASS_REF"] = AuthentikSmokeFixture.BreakGlassPassword;
        var smoke = await f.Run();
        smoke.ShouldNotLeakSecrets();
        smoke.ExitCode.ShouldBe(0);
        f.Server.Sessions.ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("change_me")]
    [InlineData("REDACTED")]
    [InlineData("TODO")]
    public async Task A_missing_or_placeholder_password_is_unproven_and_the_other_checks_still_run(string password)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Secrets["BREAK_GLASS_REF"] = password;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the akadmin login was never tested", StringComparison.Ordinal);
        result.Output.ShouldContain("OK app-one authorize", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain(static request => request.Path.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_factor_is_left_unanswered_and_no_session_exists()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.SecondFactor = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("password accepted: the flow advanced past the password stage to ak-stage-authenticator-validate, left unanswered", StringComparison.Ordinal);
        f.Server.Sessions.ShouldBe(0);
        f.Server.Requests.Count(static request => request.Method == "POST").ShouldBe(2);
    }

    [Fact]
    public async Task A_combined_login_stage_submits_the_password_once()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.CombinedLogin = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Requests.Count(static request => request.Method == "POST").ShouldBe(1);
        f.Server.Sessions.ShouldBe(0);
    }

    [Fact]
    public async Task A_session_that_cannot_be_shown_to_be_ended_fails_instead_of_passing()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.LogoutBroken = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the session that this check opened is still valid; end it in the admin interface", StringComparison.Ordinal);
        f.Server.Sessions.ShouldBe(1);
    }

    [Fact]
    public async Task An_unknown_account_is_asked_for_once_and_is_unproven()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("user: akadmin", "user: nobody", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN authentik asked for the account again instead of advancing past nobody", StringComparison.Ordinal);
        f.Server.Requests.Count(static request => request.Method == "POST").ShouldBe(1);
        f.Server.Sessions.ShouldBe(0);
    }
}
