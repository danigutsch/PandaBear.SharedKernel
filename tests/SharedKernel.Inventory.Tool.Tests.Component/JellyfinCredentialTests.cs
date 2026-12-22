using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a wrong credential fails without changing state, that a rotation moves the live password only from the previous generation, and that every transcript stays free of secrets.</summary>
public sealed class JellyfinCredentialTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task A_wrong_administrator_password_fails_and_changes_nothing(string verb)
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["KnownProxies"] = new JsonArray();
        f.Secrets["ADMIN_REF"] = "wrong-secret";
        f.Secrets.Remove("PREVIOUS_REF");

        // Act
        var result = await f.Run(verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldReportRefusedAdministrator();
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Network["KnownProxies"]!.AsArray().ShouldBeEmpty();
        f.Server.Requests.Select(static request => request.Path).ShouldBe(["/Startup/User", "/Users/AuthenticateByName"]);
    }

    [Fact]
    public async Task The_retry_with_the_right_password_succeeds()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["KnownProxies"] = new JsonArray();
        f.Secrets["ADMIN_REF"] = "wrong-secret";

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(2);
        f.Secrets["ADMIN_REF"] = JellyfinFixture.AdminPassword;
        var retry = await f.Run("apply");
        retry.ShouldNotLeakSecrets();
        retry.ShouldNotHaveWrittenUnlessApplying();
        retry.ExitCode.ShouldBe(0, retry.Output);
        f.Server.Network["KnownProxies"]!.AsArray().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_rotation_in_flight_is_reported_by_plan_and_verify_without_changing_the_password()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = JellyfinFixture.PreviousPassword;

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.ExitCode.ShouldBe(0);
        plan.Output.ShouldContain("PENDING administrator password: the server still holds the previous generation", StringComparison.Ordinal);
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(1);
        f.Server.User("keeper").Password.ShouldBe(JellyfinFixture.PreviousPassword);
    }

    [Fact]
    public async Task Apply_moves_the_live_password_to_the_declared_generation_and_signs_in_with_it()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = JellyfinFixture.PreviousPassword;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("CONVERGED administrator password moved to the declared generation", StringComparison.Ordinal);
        f.Server.User("keeper").Password.ShouldBe(JellyfinFixture.AdminPassword);
        f.Server.Writes.ShouldHaveSingleItem().Path.ShouldStartWith("/Users/", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_that_matches_neither_generation_is_a_failure_never_a_reset()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = "something-else";

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.User("keeper").Password.ShouldBe("something-else");
    }

    [Fact]
    public async Task Without_a_previous_generation_the_first_refusal_is_final()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = JellyfinFixture.PreviousPassword;
        f.Secrets.Remove("PREVIOUS_REF");

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        f.Server.Requests.Count(static request => request.Path == "/Users/AuthenticateByName").ShouldBe(1);
    }

    [Fact]
    public async Task A_previous_generation_equal_to_the_declared_one_is_not_tried_twice()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = "something-else";
        f.Secrets["PREVIOUS_REF"] = JellyfinFixture.AdminPassword;

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(2);
        f.Server.Requests.Count(static request => request.Path == "/Users/AuthenticateByName").ShouldBe(1);
    }

    [Fact]
    public async Task A_rotation_whose_password_change_was_ignored_fails_the_sign_in_with_the_declared_password()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("keeper").Password = JellyfinFixture.PreviousPassword;
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldReportRefusedAdministrator();
    }

    [Fact]
    public async Task A_blank_previous_password_variable_counts_as_no_previous_generation()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Secrets["PREVIOUS_REF"] = string.Empty;

        // Act, Assert
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
    }
}
