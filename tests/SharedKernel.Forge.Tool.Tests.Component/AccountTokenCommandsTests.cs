using System.Net;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards who gets a token from <c>forge account token create</c>, what it allows, and that its value reaches only the file.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class AccountTokenCommandsTests
{
    private const string AgentAccount = """{ "login": "someone-agents", "full_name": "someone-agents (agent)", "email": "someone-agents@example.com", "restricted": true, "is_admin": false }""";
    private const string Value = "0123456789abcdef0123456789abcdef01234567";
    private const string Created = $$"""{ "id": 12, "name": "agent-desk", "sha1": "{{Value}}" }""";

    private static readonly string[] Create = ["account", "token", "create", "someone-agents", "--title", "agent-desk", "--scope", "read:user", "--scope", "write:repository", "--forge", "https://forge.example", "--admin", "site-admin"];

    [Fact]
    public async Task Without_force_the_account_is_only_looked_up()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);
        var output = Path.Combine(scenario.Root, "agent.token");

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", output]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"would create the token agent-desk (read:user, write:repository) for someone-agents at https://forge.example/ and write it to {output}\nPreview only; nothing was changed. Pass --force to change the forge.\n");
        scenario.Forgejo.Requests.ShouldHaveSingleItem().Method.ShouldBe(HttpMethod.Get);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public async Task The_token_reaches_only_the_file_of_the_owner()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Created, Created);
        var output = Path.Combine(scenario.Root, "agent.token");

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", output, "--force"]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"created the token agent-desk (read:user, write:repository) for someone-agents at https://forge.example/, with the id 12\nwrote it to {output}\n");
        var creation = scenario.Forgejo.Requests[1];
        creation.Method.ShouldBe(HttpMethod.Post);
        creation.PathAndQuery.ShouldBe("/api/v1/admin/users/someone-agents/tokens");
        creation.Body.ShouldBe("""{"name":"agent-desk","scopes":["read:user","write:repository"]}""");
        var written = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        written.ShouldBe(Value + "\n");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(output).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Theory]
    [InlineData("""{ "full_name": "someone-agents (agent)", "email": "a@example.com", "restricted": true, "is_admin": true }""", "an administrator")]
    [InlineData("""{ "full_name": "Some One", "email": "a@example.com", "restricted": true, "is_admin": false }""", "a user, not an agent that this command created")]
    public async Task An_account_that_is_no_agent_gets_no_token(string account, string kind)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, account);

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", Path.Combine(scenario.Root, "agent.token"), "--force"]);

        // Assert
        run.ShouldFail(2, $"someone-agents exists and is {kind}. Nothing was changed.\n");
        scenario.Forgejo.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_account_that_does_not_exist_is_named()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.NotFound, "{}");

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", Path.Combine(scenario.Root, "agent.token"), "--force"]);

        // Assert
        run.ShouldFail(2, "someone-agents does not exist at https://forge.example/. Create the account first.\n");
    }

    [Theory]
    [InlineData(".config/sharedkernel-forge.json")]
    [InlineData("missing/agent.token")]
    public async Task A_file_that_cannot_be_new_is_refused_before_there_is_a_token(string path)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        var output = Path.GetFullPath(Path.Combine(scenario.Root, path));

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", output, "--force"]);

        // Assert
        run.ShouldFail(2, $"{output} must be a new file in a directory that exists. Nothing was changed.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_that_cannot_be_written_is_deleted_again()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        var output = Path.Combine(scenario.Root, new string('a', 300));
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Created, Created);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.NoContent, string.Empty);

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", output, "--force"]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldStartWith("The token was deleted again, because it could not be written: ", StringComparison.Ordinal);
        run.Error.ShouldNotContain(Value, StringComparison.Ordinal);
        scenario.Forgejo.Requests[2].Method.ShouldBe(HttpMethod.Delete);
        scenario.Forgejo.Requests[2].PathAndQuery.ShouldBe("/api/v1/admin/users/someone-agents/tokens/12");
        Directory.EnumerateFiles(scenario.Root).ShouldBeEmpty("no partly written file with the token is left");
    }

    [Fact]
    public async Task An_invalid_answer_is_not_shown()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, AgentAccount);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Created, $$"""{ "sha1": "{{Value}}" }""");

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", Path.Combine(scenario.Root, "agent.token"), "--force"]);

        // Assert
        run.ShouldFail(2, "Forgejo account returned an invalid response. Delete the token agent-desk of someone-agents at the forge.\n");
    }

    [Theory]
    [InlineData("all")]
    [InlineData("write:admin")]
    [InlineData("sudo")]
    public async Task A_scope_that_an_agent_never_needs_is_refused(string scope)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";

        // Act
        var run = await scenario.RunInClone([.. Create, "--output", Path.Combine(scenario.Root, "agent.token"), "--scope", scope, "--force"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_without_a_scope_is_refused()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Input = "admin-secret\n";
        var output = Path.Combine(scenario.Root, "agent.token");

        // Act
        var run = await scenario.RunInClone("account", "token", "create", "someone-agents", "--title", "agent-desk", "--output", output, "--forge", "https://forge.example", "--admin", "site-admin", "--force");

        // Assert
        run.ExitCode.ShouldBe(1);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }
}
