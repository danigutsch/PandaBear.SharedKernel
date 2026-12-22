using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the OIDC credential probe judges each answer of the token endpoint, so that an answer that says nothing about the credential is never a pass.</summary>
public sealed class ForgejoSmokeProviderTests
{
    [Fact]
    public async Task A_provider_that_issues_a_token_for_an_invalid_code_is_unproven()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Reply("""{"access_token":"x"}""");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the provider issued a token for a deliberately invalid code", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "<html>Bad Gateway</html>")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_request"}""")]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":5}""")]
    public async Task An_answer_that_says_nothing_about_the_client_is_unproven(HttpStatusCode status, string body)
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Reply(body, status);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"UNPROVEN the token endpoint answered HTTP {(int)status} with error", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_from_the_token_endpoint_is_unproven_and_not_followed()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Found("https://elsewhere.test/token");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the token endpoint answered HTTP 302", StringComparison.Ordinal);
        f.Provider.Requests.Count(static request => request.Method == "POST").ShouldBe(1);
    }

    [Fact]
    public async Task A_discovery_page_with_endpoints_on_another_origin_fails_while_the_credential_still_passes()
    {
        // Arrange
        using var f = new ForgejoSmokeFixture();
        f.Provider.Jwks = "https://elsewhere.test/jwks/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("not on the declared origin", StringComparison.Ordinal);
        result.Output.ShouldContain("OK the forge-client OIDC client credential is accepted", StringComparison.Ordinal);
    }
}
