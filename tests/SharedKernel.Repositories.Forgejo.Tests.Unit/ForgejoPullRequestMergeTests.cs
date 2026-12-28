using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Repositories.Forgejo.Tests.Unit;

/// <summary>Guards how the Forgejo pull request store marks ready, reads checks and merges.</summary>
public sealed class ForgejoPullRequestMergeTests
{
    private const string Head = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    /// <summary>The number of the pull request in every test.</summary>
    private const int Number = 7;
    private static readonly ProductInfoHeaderValue UserAgent = new("sharedkernel-test", "1.0");
    private static readonly Uri Server = new("https://forge.example");

    [Theory]
    [InlineData("WIP: Add CSV", "Add CSV")]
    [InlineData("wip:Add CSV", "Add CSV")]
    [InlineData("[WIP] Add CSV", "Add CSV")]
    [InlineData("  [wip]   Add CSV", "Add CSV")]
    public async Task A_draft_is_made_ready_by_taking_the_prefix_from_its_title(string title, string expected)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $$"""{ "title": "{{title}}", "draft": true }""");
        handler.EnqueueJson(HttpStatusCode.Created, $$"""{ "title": "{{expected}}", "draft": false }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        await new ForgejoPullRequestStore(connection).MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        handler.Requests[0].PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls/7");
        handler.Requests[1].Method.ShouldBe(HttpMethod.Patch);
        handler.Requests[1].Body.ShouldBe($$"""{"title":"{{expected}}"}""");
    }

    [Fact]
    public async Task A_pull_request_that_is_ready_is_left_alone()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "title": "Add CSV", "draft": false }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        await new ForgejoPullRequestStore(connection).MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_instance_with_other_draft_prefixes_is_reported()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{ "title": "Draft: Add CSV", "draft": true }""");
        handler.EnqueueJson(HttpStatusCode.Created, """{ "title": "Draft: Add CSV", "draft": true }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

        // Act
        Func<Task> mark = async () => await store.MarkReady(Number, TestContext.Current.CancellationToken);

        // Assert
        var exception = await mark.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe($"Forgejo pull requests: pull request {Number} of owner/name is still a draft. The instance probably marks drafts in another way than WIP: or [WIP].");
    }

    [Theory]
    [InlineData("success", 2, """[{ "context": "build", "status": "success" }, { "context": "test", "status": "success" }]""", CommitCheckState.Passed, "")]
    [InlineData("pending", 0, "[]", CommitCheckState.None, "")]
    [InlineData("pending", 2, """[{ "context": "build", "status": "success" }, { "context": "test", "status": "pending" }]""", CommitCheckState.Pending, "test")]
    [InlineData("failure", 2, """[{ "context": "build", "status": "failure" }, { "context": "test", "status": "pending" }]""", CommitCheckState.Failed, "build,test")]
    [InlineData("error", 1, """[{ "context": "build", "status": "error" }]""", CommitCheckState.Failed, "build")]
    [InlineData("warning", 1, """[{ "context": "build", "status": "warning" }]""", CommitCheckState.Failed, "build")]
    [InlineData("skipped", 1, """[{ "context": "docs", "status": "skipped" }]""", CommitCheckState.None, "")]
    [InlineData("failure", 60, """[{ "context": "build", "status": "success" }]""", CommitCheckState.Failed, "")]
    [InlineData("something-new", 1, "[]", CommitCheckState.Failed, "")]
    public async Task The_state_that_the_forge_computed_decides_and_no_status_is_not_passed(string state, int total, string statuses, CommitCheckState expected, string notPassed)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $$"""{ "state": "{{state}}", "total_count": {{total}}, "statuses": {{statuses}} }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        var checks = await new ForgejoPullRequestStore(connection).ReadChecks(Head, TestContext.Current.CancellationToken);

        // Assert
        checks.State.ShouldBe(expected);
        checks.Total.ShouldBe(total);
        string.Join(',', checks.NotPassed).ShouldBe(notPassed);
        handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe($"/api/v1/repos/owner/name/commits/{Head}/status");
    }

    [Theory]
    [InlineData("main")]
    [InlineData("../../admin")]
    public async Task A_commit_is_named_by_its_full_hash(string commit)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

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
    public async Task A_merge_always_sends_the_commit_that_it_expects(PullRequestMergeMethod method, string expected)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        var merge = await new ForgejoPullRequestStore(connection).Merge(Number, Head, method, TestContext.Current.CancellationToken);

        // Assert
        merge.ShouldBe(new PullRequestMerge(PullRequestMergeOutcome.Merged, null));
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls/7/merge");
        request.Body.ShouldBe($$"""{"Do":"{{expected}}","head_commit_id":"{{Head}}"}""");
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, """{ "message": "head out of date" }""", PullRequestMergeOutcome.HeadMoved, "head out of date")]
    [InlineData(HttpStatusCode.Conflict, """{ "message": "Head Out Of Date" }""", PullRequestMergeOutcome.HeadMoved, "Head Out Of Date")]
    [InlineData(HttpStatusCode.Conflict, """{ "message": "merge conflicts" }""", PullRequestMergeOutcome.Refused, "merge conflicts")]
    [InlineData(HttpStatusCode.MethodNotAllowed, """{ "message": "Work in progress PRs cannot be merged" }""", PullRequestMergeOutcome.Refused, "Work in progress PRs cannot be merged")]
    [InlineData(HttpStatusCode.MethodNotAllowed, """{ "message": "head out of date" }""", PullRequestMergeOutcome.Refused, "head out of date")]
    [InlineData(HttpStatusCode.MethodNotAllowed, "", PullRequestMergeOutcome.Refused, "The forge gave no reason.")]
    public async Task A_merge_that_the_forge_does_not_do_is_a_result(HttpStatusCode status, string answer, PullRequestMergeOutcome outcome, string reason)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(status, answer);
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        var merge = await new ForgejoPullRequestStore(connection).Merge(Number, Head, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        merge.ShouldBe(new PullRequestMerge(outcome, reason));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Locked)]
    public async Task Another_refusal_of_a_merge_is_an_error(HttpStatusCode status)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(status, """{ "message": "no" }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

        // Act
        Func<Task> merge = async () => await store.Merge(Number, Head, PullRequestMergeMethod.Squash, TestContext.Current.CancellationToken);

        // Assert
        var exception = await merge.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain($"HTTP {(int)status}", StringComparison.Ordinal);
    }
}
