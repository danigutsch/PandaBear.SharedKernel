namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every Jellyfin command refuses, before any request beyond the sign-in, an account that is not the declared administrator or is not an administrator.</summary>
public sealed class JellyfinCallerTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task A_declared_account_that_is_not_an_administrator_is_refused_before_any_change(string verb)
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Users.First(static user => user.Name == "keeper").Policy["IsAdministrator"] = false;

        // Act
        var result = await f.Run(verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Refused: Jellyfin account 'keeper' is not an administrator", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Requests.Select(static request => request.Path).ShouldBe(["/Startup/User", "/Users/AuthenticateByName"]);
    }

    [Fact]
    public async Task A_sign_in_that_returns_another_account_is_refused()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.ReportedName = "someone-else";

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Refused: the Jellyfin sign-in for account 'keeper' returned a different account.", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_declared_administrator_is_accepted()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();

        // Act, Assert
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
    }
}
