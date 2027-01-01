using System.Net;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>Guards what <see cref="AgentAccounts"/> asks the forge for, and that it touches only the accounts of agents.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class AgentAccountsTests
{
    [Theory]
    [InlineData(AgentAccountsScenario.Email)]
    [InlineData(null)]
    public async Task An_agent_is_found_as_the_administrator(string? email)
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, AgentAccountsScenario.Account);

        // Act
        var exists = await scenario.Accounts.Exists(AgentAccountsScenario.Name, email, TestContext.Current.CancellationToken);

        // Assert
        exists.ShouldBeTrue();
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/api/v1/users/some-agent");
        request.Message.Headers.Authorization.ShouldNotBeNull().ToString().ShouldBe("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("site-admin:admin-secret")));
    }

    [Fact]
    public async Task A_name_without_an_account_does_not_exist()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.NotFound, "{}");

        // Act
        var exists = await scenario.Accounts.Exists(AgentAccountsScenario.Name, AgentAccountsScenario.Email, TestContext.Current.CancellationToken);

        // Assert
        exists.ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{ "full_name": "some-agent (agent)", "email": "some-agent@example.com", "restricted": true, "is_admin": true }""", "an administrator")]
    [InlineData("""{ "full_name": "some-agent (agent)", "email": "some-agent@example.com", "restricted": false, "is_admin": false }""", "a user, not an agent that this command created")]
    [InlineData("""{ "full_name": "Some One", "email": "some-agent@example.com", "restricted": true, "is_admin": false }""", "a user, not an agent that this command created")]
    [InlineData("""{ "full_name": "some-agent (agent)", "email": "person@example.com", "restricted": true, "is_admin": false }""", "an agent with another email")]
    public async Task Another_account_with_the_name_is_refused_with_its_kind(string account, string kind)
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, account);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(
            async () => await scenario.Accounts.Exists(AgentAccountsScenario.Name, AgentAccountsScenario.Email, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe($"some-agent exists and is {kind}. Nothing was changed.");
    }

    [Theory]
    [InlineData("private-detail")]
    [InlineData("""{ "email": "private-detail" }""")]
    [InlineData("""{ "is_admin": "private-detail" }""")]
    public async Task An_answer_that_describes_no_account_is_refused_and_not_shown(string answer)
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, answer);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await scenario.Accounts.Exists(AgentAccountsScenario.Name, null, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("Forgejo account returned an invalid response.");
        exception.InnerException.ShouldBeNull("the cause can quote the answer");
    }

    [Fact]
    public async Task A_new_account_is_restricted_and_has_a_password_that_nobody_knows()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, AgentAccountsScenario.Account);

        // Act
        await scenario.Accounts.Create(AgentAccountsScenario.Name, AgentAccountsScenario.Email, TestContext.Current.CancellationToken);

        // Assert
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.PathAndQuery.ShouldBe("/api/v1/admin/users");
        using var body = JsonDocument.Parse(request.Body.ShouldNotBeNull());
        var account = body.RootElement;
        account.GetProperty("username").GetString().ShouldBe(AgentAccountsScenario.Name);
        account.GetProperty("email").GetString().ShouldBe(AgentAccountsScenario.Email);
        account.GetProperty("full_name").GetString().ShouldBe("some-agent (agent)");
        account.GetProperty("restricted").GetBoolean().ShouldBeTrue();
        account.GetProperty("must_change_password").GetBoolean().ShouldBeFalse("Forgejo refuses the tokens of an account that must change its password");
        account.GetProperty("password").GetString().ShouldNotBeNull().Length.ShouldBe(44);
    }

    [Fact]
    public async Task The_limits_take_away_what_an_agent_does_not_need()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, AgentAccountsScenario.Account);

        // Act
        await scenario.Accounts.Limit(AgentAccountsScenario.Name, TestContext.Current.CancellationToken);

        // Assert
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Patch);
        request.PathAndQuery.ShouldBe("/api/v1/admin/users/some-agent");
        request.Body.ShouldBe("""{"admin":false,"restricted":true,"max_repo_creation":0,"allow_create_organization":false,"allow_git_hook":false,"allow_import_local":false}""");
    }

    [Fact]
    public async Task A_refusal_names_the_request_and_shows_neither_the_password_nor_the_answer()
    {
        // Arrange
        using var scenario = new AgentAccountsScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Unauthorized, """{ "message": "private-detail" }""");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await scenario.Accounts.Limit(AgentAccountsScenario.Name, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("Forgejo account failed with HTTP 401: PATCH admin/users/some-agent.");
    }

    [Fact]
    public async Task A_forge_that_cannot_be_reached_is_a_forge_failure()
    {
        // Arrange
        using var handler = TestHttpMessageHandler.FromException(new HttpRequestException("private-detail"));
        using var accounts = new AgentAccounts(handler, new Uri("https://forge.example/"), new("test", "1"), "site-admin", "admin-secret", TimeProvider.System);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await accounts.Limit(AgentAccountsScenario.Name, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldStartWith("Forgejo account", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("admin-secret", StringComparison.Ordinal);
    }
}
