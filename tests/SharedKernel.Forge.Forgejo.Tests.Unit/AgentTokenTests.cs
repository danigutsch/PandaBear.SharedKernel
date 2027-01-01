using System.Net;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>Guards the access tokens of agents: what they allow, how they are deleted, and that no text shows a value.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class AgentTokenTests
{
    private const string Value = "0123456789abcdef";

    [Fact]
    public async Task A_token_has_the_title_and_the_scopes_that_were_asked_for()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, $$"""{ "id": 12, "sha1": "{{Value}}" }""");

        // Act
        var token = await scenario.Accounts.CreateToken(AgentAccountsScenario.Name, "desk", ["read:user", "write:issue"], TestContext.Current.CancellationToken);

        // Assert
        token.Id.ShouldBe(12);
        token.Value.ShouldBe(Value);
        token.ToString().ShouldNotBeNull().ShouldNotContain(Value, StringComparison.Ordinal);
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/api/v1/admin/users/some-agent/tokens");
        request.Body.ShouldBe("""{"name":"desk","scopes":["read:user","write:issue"]}""");
    }

    [Theory]
    [InlineData("0123456789abcdef")]
    [InlineData("""{ "sha1": "0123456789abcdef" }""")]
    [InlineData("""{ "id": 12, "sha1": "" }""")]
    [InlineData("""{ "id": 12, "sha1": "0123456789abcdef\n" }""")]
    public async Task An_answer_without_a_usable_token_says_what_to_delete_and_is_not_shown(string answer)
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, answer);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await scenario.Accounts.CreateToken(AgentAccountsScenario.Name, "desk", ["read:user"], TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("Forgejo account returned an invalid response. Delete the token desk of some-agent at the forge.");
        exception.InnerException.ShouldBeNull("the cause can quote the token");
    }

    [Fact]
    public async Task A_token_is_deleted_by_its_ID()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.NoContent, string.Empty);

        // Act
        await scenario.Accounts.DeleteToken(AgentAccountsScenario.Name, new AgentToken(12, Value), TestContext.Current.CancellationToken);

        // Assert
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Delete);
        request.PathAndQuery.ShouldBe("/api/v1/admin/users/some-agent/tokens/12");
    }

    [Fact]
    public void No_scope_gives_administration_or_everything()
    {
        // Act
        var scopes = AgentAccounts.TokenScopes;

        // Assert
        scopes.Count.ShouldBe(16);
        scopes.ShouldNotContain("all");
        scopes.ShouldAllSatisfy(static scope => scope.ShouldNotContain("admin", StringComparison.Ordinal));
    }
}
