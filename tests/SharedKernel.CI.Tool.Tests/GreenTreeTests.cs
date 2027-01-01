using System.Net;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards that <c>find-green-tree</c> skips a job only for a tree that a parent proved green, and runs it for every doubt.</summary>
[TestScope(TestScope.Component)]
public sealed class GreenTreeTests
{
    [Fact]
    public async Task A_merge_with_the_tree_of_its_green_second_parent_is_skipped()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldSkip($"parent {scenario.Head} has the tree of {scenario.Merge}, and 'check / check (pull_request)' succeeded there.");
        scenario.Forge.Requests.ShouldBe([FakeForgejoCommitStatuses.PageOf(scenario.Head, 1)], "The first parent has another tree, so its status is not read.");
    }

    [Fact]
    public async Task A_merge_with_the_tree_of_neither_parent_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.MergedAfterMainMovedOn();
        scenario.Forge.Add(scenario.Main, GreenTreeScenario.Context, "success");
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"no parent of {scenario.Merge} has its tree.");
        scenario.Forge.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("failure")]
    [InlineData("error")]
    [InlineData("warning")]
    [InlineData("skipped")]
    [InlineData("Success")]
    public async Task A_status_that_is_not_success_runs(string state)
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, state);

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"parent {scenario.Head} has the same tree, but 'check / check (pull_request)' is '{state}' there.");
    }

    [Fact]
    public async Task A_parent_without_any_status_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"parent {scenario.Head} has the same tree, but no status of a context that starts with 'check / check ('.");
    }

    [Fact]
    public async Task One_matching_context_that_failed_outweighs_another_that_succeeded()
    {
        // Arrange
        // WHY: The failure is on the second page of the fake, so a run that reads one page would skip.
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");
        scenario.Forge.Add(scenario.Head, "lint / lint (pull_request)", "success");
        scenario.Forge.Add(scenario.Head, "check / check (push)", "failure");

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"parent {scenario.Head} has the same tree, but 'check / check (push)' is 'failure' there.");
        scenario.Forge.Requests.ShouldBe([FakeForgejoCommitStatuses.PageOf(scenario.Head, 1), FakeForgejoCommitStatuses.PageOf(scenario.Head, 2)]);
    }

    [Fact]
    public async Task A_context_that_does_not_match_is_not_read_as_a_verdict()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, "check / secrets (pull_request)", "failure");
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.Find("--context", GreenTreeScenario.Context);

        // Assert
        run.ShouldSkip($"parent {scenario.Head} has the tree of {scenario.Merge}, and 'check / check (pull_request)' succeeded there.");
    }

    [Fact]
    public async Task An_exact_context_does_not_match_as_a_prefix()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.Find("--context", "check / check");

        // Assert
        run.ShouldRunTheJob($"parent {scenario.Head} has the same tree, but no status of the context 'check / check'.");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "500 InternalServerError")]
    [InlineData(HttpStatusCode.Unauthorized, "401 Unauthorized")]
    [InlineData(HttpStatusCode.Found, "302 Found")]
    public async Task A_refused_status_request_runs(HttpStatusCode status, string description)
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Failure = status;

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"the tree is not proven green: GET https://forge.example{FakeForgejoCommitStatuses.PageOf(scenario.Head, 1)} returned {description}.");
    }

    [Fact]
    public async Task A_context_with_a_line_break_cannot_add_an_output()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, "check / check (\nskip=true", "failure");

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"parent {scenario.Head} has the same tree, but 'check / check (\\u000Askip=true' is 'failure' there.");
    }

    [Fact]
    public async Task A_status_list_that_is_not_valid_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Body = """{"message":"not a status"}""";

        // Act
        var run = await scenario.Find();

        // Assert
        run.Command.ShouldSucceedQuietly();
        run.Command.Output.ShouldStartWith("run: the tree is not proven green: GET https://forge.example/", StringComparison.Ordinal);
        run.Outputs.ShouldStartWith("skip=false\nreason=", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("workflow_dispatch")]
    [InlineData("pull_request")]
    [InlineData("schedule")]
    public async Task An_event_other_than_a_push_runs(string eventName)
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.FindFor(eventName, scenario.Merge, "--context", GreenTreeScenario.Context);

        // Assert
        run.ShouldRunTheJob($"the event is '{eventName}', and only a push can repeat a tree that passed.");
        scenario.Forge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_checkout_of_another_commit_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");

        // Act
        var run = await scenario.FindFor("push", scenario.Head, "--context", GreenTreeScenario.Context);

        // Assert
        run.ShouldRunTheJob($"the checkout is at {scenario.Merge}, not at {scenario.Head}.");
    }

    [Fact]
    public async Task A_clone_of_two_generations_is_enough_to_skip()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");
        await scenario.CloneShallow(2);

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldSkip($"parent {scenario.Head} has the tree of {scenario.Merge}, and 'check / check (pull_request)' succeeded there.");
    }

    [Fact]
    public async Task A_clone_without_the_parents_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.Forge.Add(scenario.Head, GreenTreeScenario.Context, "success");
        await scenario.CloneShallow(1);

        // Act
        var run = await scenario.Find();

        // Assert
        run.ShouldRunTheJob($"the checkout holds no parent of {scenario.Merge}; a shallow checkout needs a depth of at least 2.");
    }

    [Fact]
    public async Task A_directory_that_is_not_a_git_checkout_runs()
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        Directory.Move(Path.Combine(scenario.Checkout, ".git"), Path.Combine(scenario.Checkout, "moved"));

        // Act
        var run = await scenario.Find();

        // Assert
        run.Command.ShouldSucceedQuietly();
        run.Command.Output.ShouldStartWith("run: the tree is not proven green: Command failed (128): git rev-list --parents --max-count=1 HEAD fatal: ", StringComparison.Ordinal);
        run.Outputs.ShouldStartWith("skip=false\nreason=", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GreenTreeScenario.Token, "token " + GreenTreeScenario.Token)]
    [InlineData(null, null)]
    public async Task The_token_is_sent_to_the_forge_and_never_written(string? token, string? authorization)
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        scenario.EnvironmentToken = token;
        scenario.Forge.Failure = HttpStatusCode.Forbidden;

        // Act
        var run = await scenario.Find();

        // Assert
        scenario.Forge.Authorizations.ShouldBe([authorization]);
        var written = run.Command.Output + run.Command.Error + run.Outputs;
        written.ShouldNotContain(GreenTreeScenario.Token, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Pass one of --context and --context-prefix.")]
    [InlineData("Pass one of --context and --context-prefix.", "--context", "a", "--context-prefix", "a")]
    [InlineData("--context requires a value.", "--context", "")]
    [InlineData("--context-prefix requires a value.", "--context-prefix", "")]
    [InlineData("--sha requires a full Git object ID.", "--context", "a", "--sha", "main")]
    public async Task An_incomplete_command_line_is_an_error_and_not_an_answer(string message, params string[] arguments)
    {
        // Arrange
        using var scenario = await GreenTreeScenario.Merged();
        string[] sha = arguments.Contains("--sha") ? [] : ["--sha", scenario.Merge];

        // Act
        var run = await scenario.Invoke(["--event", "push", .. sha, .. arguments]);

        // Assert
        run.Command.ShouldFail(1, message);
        run.Outputs.ShouldBeEmpty();
    }
}
