using System.Net;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards what <c>forge account create</c> asks the forge for, and that no password is shown.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class AccountCommandsTests
{
    private const string AgentAccount = """{ "login": "someone-agents", "full_name": "someone-agents (agent)", "email": "someone-agents@example.com", "restricted": true, "is_admin": false }""";

    private static readonly string[] Create = ["account", "create", "someone-agents", "--type", "agent", "--email", "someone-agents@example.com", "--forge", "https://forge.example", "--admin", "site-admin"];

    [Fact]
    public async Task Without_force_the_account_is_only_looked_up()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.NotFound, "{}");

        // Act
        var run = await scenario.RunInClone(Create);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("would create the agent someone-agents <someone-agents@example.com> at https://forge.example/\nPreview only; nothing was changed. Pass --force to change the forge.\n");
        scenario.Forgejo.Requests.ShouldHaveSingleItem().Method.ShouldBe(HttpMethod.Get);
    }

    [Fact]
    public async Task A_new_account_is_created_restricted_and_then_limited()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.NotFound, "{}");
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Created, AgentAccount);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);

        // Act
        var run = await scenario.RunInClone([.. Create, "--force"]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("created the agent someone-agents <someone-agents@example.com> at https://forge.example/\nlimited someone-agents: restricted, no administrator, no repositories or organizations of its own\n");
        var creation = scenario.Forgejo.Requests[1];
        creation.Method.ShouldBe(HttpMethod.Post);
        creation.PathAndQuery.ShouldBe("/api/v1/admin/users");
        using var created = JsonDocument.Parse(creation.Body.ShouldNotBeNull());
        created.RootElement.GetProperty("restricted").GetBoolean().ShouldBeTrue();
        created.RootElement.GetProperty("full_name").GetString().ShouldBe("someone-agents (agent)", userMessage: "the mark is set at once, so a failed second request leaves a known agent");
        created.RootElement.GetProperty("must_change_password").GetBoolean().ShouldBeFalse("Forgejo refuses the tokens of an account that must change its password");
        var password = created.RootElement.GetProperty("password").GetString().ShouldNotBeNull();
        password.Length.ShouldBe(44);
        run.Output.ShouldNotContain(password, StringComparison.Ordinal);
        var limits = scenario.Forgejo.Requests[2];
        limits.Method.ShouldBe(HttpMethod.Patch);
        limits.PathAndQuery.ShouldBe("/api/v1/admin/users/someone-agents");
        limits.Body.ShouldBe("""{"admin":false,"restricted":true,"max_repo_creation":0,"allow_create_organization":false,"allow_git_hook":false,"allow_import_local":false}""");
        scenario.Forgejo.Requests.ShouldAllSatisfy(static request =>
            request.Message.Headers.Authorization.ShouldNotBeNull().ToString().ShouldBe("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("site-admin:admin-secret"))));
    }

    [Fact]
    public async Task An_account_whose_limits_failed_is_limited_by_a_second_run()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);

        // Act
        var run = await scenario.RunInClone([.. Create, "--force"]);

        // Assert
        run.ShouldSucceed();
        scenario.Forgejo.Requests.Select(static request => request.Method).ShouldBe([HttpMethod.Get, HttpMethod.Patch]);
    }

    [Theory]
    [InlineData("""{ "full_name": "someone-agents (agent)", "email": "someone-agents@example.com", "restricted": true, "is_admin": true }""", "an administrator")]
    [InlineData("""{ "full_name": "someone-agents (agent)", "email": "someone-agents@example.com", "restricted": false, "is_admin": false }""", "a user, not an agent that this command created")]
    [InlineData("""{ "full_name": "Some One", "email": "someone-agents@example.com", "restricted": true, "is_admin": false }""", "a user, not an agent that this command created")]
    [InlineData("""{ "full_name": "someone-agents (agent)", "email": "person@example.com", "restricted": true, "is_admin": false }""", "an agent with another email")]
    public async Task Another_account_with_the_name_is_named_and_not_changed(string account, string kind)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, account);

        // Act
        var run = await scenario.RunInClone([.. Create, "--force"]);

        // Assert
        run.ShouldFail(2, $"someone-agents exists and is {kind}. Nothing was changed.\n");
        scenario.Forgejo.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\n")]
    [InlineData("admin\u001bsecret\n")]
    public async Task Without_a_usable_password_nothing_is_sent(string? input)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = input;

        // Act
        var run = await scenario.RunInClone([.. Create, "--force"]);

        // Assert
        run.ShouldFail(2, "The password of the administrator must be the first line of standard input, from a pipe or a file. It is missing, empty or holds a control character.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refusal_shows_neither_the_password_nor_the_answer()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Unauthorized, """{"message":"answer-detail"}""");

        // Act
        var run = await scenario.RunInClone([.. Create, "--force"]);

        // Assert
        run.ShouldFail(2, "Forgejo account failed with HTTP 401: GET users/someone-agents.\n");
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("user")]
    public async Task A_type_without_rules_is_refused(string type)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";

        // Act
        var run = await scenario.RunInClone([.. Create.Select(argument => argument == "agent" ? type : argument), "--force"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a?b")]
    public async Task A_name_that_changes_the_path_is_refused(string name)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";

        // Act
        var run = await scenario.RunInClone([.. Create.Select(argument => argument == "someone-agents" ? name : argument), "--force"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("The account name must start with", StringComparison.Ordinal);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }
}
