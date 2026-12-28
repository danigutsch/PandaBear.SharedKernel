using System.Net;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Guards how the GitHub pull request store marks ready, reads checks and merges.</summary>
public sealed class GitHubPullRequestMergeTests
{
    private const string Head = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    /// <summary>The number of the pull request in every test.</summary>
    private const int Number = 7;

    [Fact]
    public async Task A_draft_is_made_ready_through_the_mutation_with_its_node()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "node_id": "PR_1", "draft": true }""");
        handler.EnqueueJson(HttpStatusCode.OK, """{ "data": { "markPullRequestReadyForReview": { "pullRequest": { "isDraft": false } } } }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        await new GitHubPullRequestStore("owner/name", connection).MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/name/pulls/7");
        handler.Requests[1].Method.ShouldBe(HttpMethod.Post);
        handler.Requests[1].PathAndQuery.ShouldBe("/graphql");
        handler.Requests[1].Body.ShouldBe(
            """{"query":"mutation($id: ID!) { markPullRequestReadyForReview(input: { pullRequestId: $id }) { pullRequest { isDraft } } }","variables":{"id":"PR_1"}}""");
    }

    [Fact]
    public async Task A_pull_request_that_is_ready_is_left_alone()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "node_id": "PR_1", "draft": false }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        await new GitHubPullRequestStore("owner/name", connection).MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("""{ "errors": [{ "message": "Resource not accessible" }], "data": { "markPullRequestReadyForReview": null } }""")]
    [InlineData("""{ "data": { "markPullRequestReadyForReview": { "pullRequest": { "isDraft": true } } } }""")]
    [InlineData("""{ "data": null }""")]
    public async Task A_mutation_that_did_not_work_is_an_error(string answer)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "node_id": "PR_1", "draft": true }""");
        handler.EnqueueJson(HttpStatusCode.OK, answer);
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> mark = async () => await store.MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        var exception = await mark.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe($"GitHub pull requests: GitHub did not make pull request {Number} of owner/name ready for review. The token may lack the permission to change pull requests.");
    }

    [Theory]
    [InlineData("""[{ "name": "build", "status": "completed", "conclusion": "success" }]""", "[]", CommitCheckState.Passed, 1, "")]
    [InlineData("[]", """[{ "context": "ci", "state": "success" }]""", CommitCheckState.Passed, 1, "")]
    [InlineData("[]", "[]", CommitCheckState.None, 0, "")]
    [InlineData("""[{ "name": "docs", "status": "completed", "conclusion": "skipped" }, { "name": "lint", "status": "completed", "conclusion": "neutral" }]""", "[]", CommitCheckState.None, 2, "")]
    [InlineData("""[{ "name": "build", "status": "completed", "conclusion": "success" }, { "name": "test", "status": "in_progress", "conclusion": null }]""", "[]", CommitCheckState.Pending, 2, "test")]
    [InlineData("""[{ "name": "build", "status": "queued", "conclusion": null }]""", """[{ "context": "ci", "state": "failure" }]""", CommitCheckState.Failed, 2, "ci,build")]
    [InlineData("""[{ "name": "build", "status": "completed", "conclusion": "success" }]""", """[{ "context": "ci", "state": "pending" }]""", CommitCheckState.Pending, 2, "ci")]
    [InlineData("""[{ "name": "build", "status": "completed", "conclusion": "success" }]""", """[{ "context": "ci", "state": "error" }]""", CommitCheckState.Failed, 2, "ci")]
    [InlineData("""[{ "name": "a", "status": "completed", "conclusion": "cancelled" }]""", "[]", CommitCheckState.Failed, 1, "a")]
    [InlineData("""[{ "name": "a", "status": "completed", "conclusion": "timed_out" }]""", "[]", CommitCheckState.Failed, 1, "a")]
    [InlineData("""[{ "name": "a", "status": "completed", "conclusion": "action_required" }]""", "[]", CommitCheckState.Failed, 1, "a")]
    [InlineData("""[{ "name": "a", "status": "completed", "conclusion": "stale" }]""", "[]", CommitCheckState.Failed, 1, "a")]
    [InlineData("""[{ "name": "a", "status": "completed", "conclusion": "failure" }]""", "[]", CommitCheckState.Failed, 1, "a")]
    public async Task Check_runs_and_statuses_count_together(string runs, string statuses, CommitCheckState expected, int total, string notPassed)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(runs);
        using var handler = new TestHttpMessageHandler();
        var count = runs == "[]" ? 0 : runs.Split("\"name\"").Length - 1;
        handler.EnqueueJson(HttpStatusCode.OK, $$"""{ "total_count": {{count}}, "check_runs": {{runs}} }""");
        handler.EnqueueJson(HttpStatusCode.OK, $$"""{ "state": "pending", "total_count": 0, "statuses": {{statuses}} }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        var checks = await new GitHubPullRequestStore("owner/name", connection).ReadChecks(Head, TestContext.Current.CancellationToken);

        // Assert
        checks.State.ShouldBe(expected);
        checks.Total.ShouldBe(total);
        string.Join(',', checks.NotPassed).ShouldBe(notPassed);
        handler.Requests[0].PathAndQuery.ShouldBe($"/repos/owner/name/commits/{Head}/check-runs?filter=latest&per_page=100&page=1");
        handler.Requests[1].PathAndQuery.ShouldBe($"/repos/owner/name/commits/{Head}/status?per_page=100");
    }

    [Fact]
    public async Task Check_runs_of_a_second_page_are_read()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "total_count": 2, "check_runs": [{ "name": "a", "status": "completed", "conclusion": "success" }] }""");
        handler.EnqueueJson(HttpStatusCode.OK, """{ "total_count": 2, "check_runs": [{ "name": "b", "status": "completed", "conclusion": "failure" }] }""");
        handler.EnqueueJson(HttpStatusCode.OK, """{ "state": "pending", "total_count": 0, "statuses": [] }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        var checks = await new GitHubPullRequestStore("owner/name", connection).ReadChecks(Head, TestContext.Current.CancellationToken);

        // Assert
        checks.State.ShouldBe(CommitCheckState.Failed);
        checks.Total.ShouldBe(2);
        checks.NotPassed.ShouldBe(["b"]);
        handler.Requests[1].PathAndQuery.ShouldEndWith("&page=2", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("main")]
    [InlineData("aaaaaaa")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/")]
    public async Task A_commit_is_named_by_its_full_hash(string commit)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> read = async () => await store.ReadChecks(commit, TestContext.Current.CancellationToken);
        Func<Task> merge = async () => await store.Merge(Number, commit, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<ArgumentException>();
        await merge.ShouldThrow<ArgumentException>();
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PullRequestMergeMethod.Squash, "squash")]
    [InlineData(PullRequestMergeMethod.Merge, "merge")]
    public async Task A_merge_names_the_commit_that_it_expects(PullRequestMergeMethod method, string expected)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "sha": "bbbb", "merged": true, "message": "Pull Request successfully merged" }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        var merge = await new GitHubPullRequestStore("owner/name", connection).Merge(Number, Head, method, TestContext.Current.CancellationToken);

        // Assert
        merge.ShouldBe(new PullRequestMerge(PullRequestMergeOutcome.Merged, null));
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Put);
        request.PathAndQuery.ShouldBe("/repos/owner/name/pulls/7/merge");
        request.Body.ShouldBe($$"""{"sha":"{{Head}}","merge_method":"{{expected}}"}""");
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, """{ "message": "Head branch was modified. Review and try the merge again." }""", PullRequestMergeOutcome.HeadMoved, "Head branch was modified. Review and try the merge again.")]
    [InlineData(HttpStatusCode.MethodNotAllowed, """{ "message": "Pull Request is not mergeable" }""", PullRequestMergeOutcome.Refused, "Pull Request is not mergeable")]
    [InlineData(HttpStatusCode.MethodNotAllowed, "not json", PullRequestMergeOutcome.Refused, "The forge gave no reason.")]
    [InlineData(HttpStatusCode.OK, """{ "merged": false, "message": "Line one\nline two" }""", PullRequestMergeOutcome.Refused, "Line one line two")]
    public async Task A_merge_that_the_forge_does_not_do_is_a_result(HttpStatusCode status, string answer, PullRequestMergeOutcome outcome, string reason)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(status, answer);
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        var merge = await new GitHubPullRequestStore("owner/name", connection).Merge(Number, Head, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        merge.ShouldBe(new PullRequestMerge(outcome, reason));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task A_merge_without_permission_is_an_error(HttpStatusCode status)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(status, """{ "message": "Not Found" }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> merge = async () => await store.Merge(Number, Head, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        var exception = await merge.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain($"HTTP {(int)status}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_reason_is_cut()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.MethodNotAllowed, $$"""{ "message": "{{new string('x', 500)}}" }""");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);

        // Act
        var merge = await new GitHubPullRequestStore("owner/name", connection).Merge(Number, Head, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        merge.Reason.ShouldNotBeNull().Length.ShouldBe(300);
    }
}
