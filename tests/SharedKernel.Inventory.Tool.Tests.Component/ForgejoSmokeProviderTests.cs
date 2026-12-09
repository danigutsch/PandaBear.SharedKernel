using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the OIDC credential probe judges each answer of the token endpoint, so that an answer that says nothing about the credential is never a pass.</summary>
public sealed class ForgejoSmokeProviderTests
{
    [Fact]
    public async Task A_provider_that_issues_a_token_for_an_invalid_code_is_unproven()
    {
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Reply("""{"access_token":"x"}""");
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: the provider issued a token for a deliberately invalid code", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "<html>Bad Gateway</html>")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_request"}""")]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":5}""")]
    public async Task An_answer_that_says_nothing_about_the_client_is_unproven(HttpStatusCode status, string body)
    {
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Reply(body, status);
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL UNPROVEN: the token endpoint answered HTTP {(int)status} with error", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_from_the_token_endpoint_is_unproven_and_not_followed()
    {
        using var f = new ForgejoSmokeFixture();
        f.Provider.TokenReply = ScriptedAnswer.Found("https://elsewhere.test/token");
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: the token endpoint answered HTTP 302", StringComparison.Ordinal);
        f.Provider.Requests.Count(static request => request.Method == "POST").ShouldBe(1);
    }

    [Fact]
    public async Task A_discovery_page_with_endpoints_on_another_origin_fails_while_the_credential_still_passes()
    {
        using var f = new ForgejoSmokeFixture();
        f.Provider.Jwks = "https://elsewhere.test/jwks/";
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("not on the declared origin", StringComparison.Ordinal);
        result.Output.ShouldContain("OK the forge-client OIDC client credential is accepted", StringComparison.Ordinal);
    }
}
