namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the production defaults read the environment and fail closed when the endpoint is unreachable.</summary>
public sealed class TechnitiumDefaultsTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    [InlineData("apply")]
    public async Task Adblock_reads_the_process_environment_and_fails_closed_on_an_unreachable_endpoint(string verb)
    {
        // Arrange
        using var fixture = new TechnitiumDefaultsFixture(present: true);

        // Act
        var result = await fixture.Run("adblock", verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnconfirmedByTheDnsServer();
    }

    [Fact]
    public async Task Adblock_without_the_environment_credential_stops_before_connecting()
    {
        // Arrange
        using var fixture = new TechnitiumDefaultsFixture(present: false);

        // Act
        var result = await fixture.Run("adblock", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnconfirmedByTheDnsServer();
    }

    [Fact]
    public async Task Mint_uses_the_environment_and_fails_closed_on_an_unreachable_endpoint()
    {
        // Arrange
        using var fixture = new TechnitiumDefaultsFixture(present: true);

        // Act
        var result = await fixture.Run("metrics-token", "mint", "--output", fixture.TokenFile);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("did not complete", StringComparison.Ordinal);
        File.Exists(fixture.TokenFile).ShouldBeFalse();
    }

    [Fact]
    public async Task Mint_without_the_environment_credential_stops_before_connecting()
    {
        // Arrange
        using var fixture = new TechnitiumDefaultsFixture(present: false);

        // Act
        var result = await fixture.Run("metrics-token", "mint", "--output", fixture.TokenFile);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("credential is missing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reads_the_token_from_the_process_environment_and_does_not_keep_an_unmeasured_token()
    {
        // Arrange
        using var fixture = new TechnitiumDefaultsFixture(present: true);

        // Act
        var result = await fixture.Run("metrics-token", "verify", "--token-env", fixture.Variable);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("cannot read the metrics endpoint", StringComparison.Ordinal);
    }
}
