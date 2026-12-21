using System.Net;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Guards how the GitHub pull request store finds and opens pull requests.</summary>
public sealed class GitHubPullRequestStoreTests
{
    [Fact]
    public async Task Finding_asks_for_the_branch_of_the_owner_and_ignores_a_fork()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $"[{ForgeAnswers.PullRequest(6, "agent/1", "owner/fork")}, {ForgeAnswers.PullRequest(7, "agent/1")}]");
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        var found = await store.FindOpen("agent/1", TestContext.Current.CancellationToken);
        var missing = await store.FindOpen("agent/2", TestContext.Current.CancellationToken);

        // Assert
        found.ShouldBe(new RepositoryPullRequest(7, "Title", "agent/1", "main", true, new Uri("https://github.com/owner/name/pull/7")));
        missing.ShouldBeNull();
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/name/pulls?state=open&head=owner%3Aagent%2F1&sort=created&direction=asc&per_page=50&page=1");
    }

    [Fact]
    public async Task Creating_asks_for_a_draft()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, ForgeAnswers.PullRequest(7, "agent/1"));
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        var created = await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        created.Number.ShouldBe(7);
        created.IsDraft.ShouldBeTrue();
        var request = handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/repos/owner/name/pulls");
        request.Body.ShouldBe("""{"title":"Title","body":"Body","head":"agent/1","base":"main","draft":true}""");
    }

    [Fact]
    public async Task A_repository_without_drafts_gets_no_pull_request_that_is_ready_to_merge()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.UnprocessableEntity, "{}");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        var exception = await create.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("422", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_pull_request_that_is_not_a_draft_and_cannot_be_closed_is_named(HttpStatusCode status)
    {
        // Arrange
        const int Number = 7;
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, ForgeAnswers.PullRequest(Number, "agent/1", draft: false));
        handler.EnqueueJson(status, "{}");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        var exception = await create.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain($"pull request {Number} of owner/name", StringComparison.Ordinal);
        exception.Message.ShouldContain("still open", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_that_is_not_a_draft_is_closed_even_when_the_caller_stops()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        using var answers = new TestHttpMessageHandler();
        answers.EnqueueJson(HttpStatusCode.Created, ForgeAnswers.PullRequest(7, "agent/1", draft: false));
        answers.EnqueueJson(HttpStatusCode.OK, "{}");
        using var handler = new CancelOnPatchHandler(answers, caller);
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), caller.Token);

        // Assert
        await create.ShouldThrow<InvalidOperationException>();
        answers.Requests.Count.ShouldBe(2);
        answers.Requests[1].Body.ShouldBe("""{"state":"closed"}""");
    }

    [Fact]
    public async Task An_answer_that_does_not_say_draft_counts_as_ready_to_merge_and_is_closed()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, """{ "number": 7 }""");
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubPullRequestStore("owner/name", connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        await create.ShouldThrow<InvalidOperationException>();
        handler.Requests.Count.ShouldBe(2);
        handler.Requests[1].PathAndQuery.ShouldEndWith("/repos/owner/name/pulls/7", StringComparison.Ordinal);
    }
}
