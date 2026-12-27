using System.Net;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards what the <c>forge</c> command line does with its arguments, its configuration and the forge.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class ForgeCommandLineTests
{
    [Fact]
    public async Task Without_force_the_train_reads_the_queue_and_changes_nothing()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.Run("train");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe(
            """
            owner/name at https://forge.example/: no token
            #5 feat/a -> main: success, 0 behind, mergeable
            would merge #5
            Preview only; nothing was merged, rebased or pushed. Pass --force to run the train.

            """,
            userMessage: "a preview needs no token and no signing key");
        scenario.Forgejo.Requests.ShouldAllSatisfy(static request => request.Method.ShouldBe(HttpMethod.Get));
    }

    [Fact]
    public async Task One_pull_request_lands_at_the_head_that_was_judged()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Token = "secret";
        scenario.EnqueueOneGreenPullRequest(5);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, "{}");
        scenario.Forgejo.EnqueueJson(HttpStatusCode.OK, """{ "state": "closed", "merged": true, "head": { "sha": "abc" } }""");

        // Act
        var run = await scenario.Run("train", "5", "--force");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("owner/name at https://forge.example/: token from FORGEJO_TOKEN\n#5 feat/a MERGED\n");
        var merge = scenario.Forgejo.Requests[4];
        merge.PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls/5/merge");
        merge.Body.ShouldBe("""{"Do":"merge","head_commit_id":"abc","delete_branch_after_merge":true}""");
        merge.Message.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("secret");
    }

    [Fact]
    public async Task A_command_that_acts_refuses_to_start_without_a_token()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.Run("stack", "land", "7", "--force");

        // Assert
        run.ShouldFail(2, "No token was found: git has no credential for https://forge.example/, and FORGEJO_TOKEN is used only with --forgejo, which names the instance that it is for. A command with --force changes the forge and needs a token with write access to the repository.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_root_without_the_configuration_file_is_named()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.RemoveConfiguration();

        // Act
        var run = await scenario.Run("train");

        // Assert
        run.ShouldFail(2, ".config/sharedkernel-forge.json does not exist.\n");
    }

    [Fact]
    public async Task A_refused_request_is_reported_by_its_status_and_not_by_the_answer()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Forgejo.EnqueueJson(HttpStatusCode.Forbidden, """{"message":"token-detail"}""");

        // Act
        var run = await scenario.Run("stack", "view", "7");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("403", StringComparison.Ordinal);
        run.Error.ShouldNotContain("token-detail", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_title_cannot_write_control_characters_to_the_terminal()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.EnqueueOneGreenPullRequest(5, "feat: \u001b[2J cleared");

        // Act
        var run = await scenario.Run("stack", "view", "5");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
        run.Output.ShouldStartWith("owner/name at https://forge.example/: no token\n1. #5 feat/a -> main: success, 0 behind, mergeable feat: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_detached_train_is_this_command_again_with_a_log_and_without_detach()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Token = "secret";

        // Act
        var run = await scenario.Run("train", "--force", "--detach", "--watch", "--hours", "8");

        // Assert
        run.ShouldSucceed();
        var log = Path.Combine(scenario.Root, ".git", "merge-train.log");
        scenario.Detached.ShouldHaveSingleItem().ShouldBe(
            ["train", "--force", "--forgejo", "https://forge.example/", "--repository", "owner/name", "--root", scenario.Root, "--hours", "8", "--interval", "60", "--log", log, "--watch"],
            "the token travels in the environment and never in an argument");
        run.Output.ShouldBe($"owner/name at https://forge.example/: token from FORGEJO_TOKEN\ntrain started as process 4242; it outlives this shell. Log: {log}\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(new[] { "train", "--detach" }, "--detach starts a train, so it needs --force and takes no pull request number.")]
    [InlineData(new[] { "train", "--ignore-checks" }, "--ignore-checks needs the number of one pull request.")]
    [InlineData(new[] { "train", "--hours", "0" }, "--hours requires a number above 0 and at most 168.")]
    [InlineData(new[] { "train", "--interval", "1" }, "--interval requires a whole number from 5 to 3600.")]
    [InlineData(new[] { "stack", "land", "0" }, "The pull request number must be above 0.")]
    [InlineData(new[] { "stack", "submit", "--upload-pack=x" }, "A branch name holds ASCII letters, digits, '-', '_', '.' and '/', and starts with a letter or a digit.")]
    [InlineData(new[] { "stack", "restack", "3", "--old-base", "main" }, "--old-base requires a full Git object ID.")]
    public async Task An_argument_outside_the_rules_is_refused_before_anything_runs(string[] arguments, string expected)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.Run(arguments);

        // Assert
        run.ExitCode.ShouldNotBe(0);
        run.Error.ShouldContain(expected, StringComparison.Ordinal);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_diagram_directive_shows_the_parse_and_runs_nothing()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.Run("[diagram]", "stack", "land", "7", "--force");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("[ stack [ land <7>", StringComparison.Ordinal);
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }
}
