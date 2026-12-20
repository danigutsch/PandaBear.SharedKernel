using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Repositories.Forgejo.Tests.Unit;

/// <summary>Guards how the Forgejo pull request store finds and opens pull requests.</summary>
public sealed class ForgejoPullRequestStoreTests
{
    private static readonly ProductInfoHeaderValue UserAgent = new("sharedkernel-test", "1.0");
    private static readonly Uri Server = new("https://forge.example");

    [Fact]
    public async Task Finding_ignores_the_same_branch_name_in_a_fork()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(LinkedPages.Counted($"[{ForgeAnswers.PullRequest(6, "agent/1", "stranger/name")}, {ForgeAnswers.PullRequest(7, "agent/1")}]", 2));
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        var found = await new ForgejoPullRequestStore(connection).FindOpen("agent/1", TestContext.Current.CancellationToken);

        // Assert
        found.ShouldNotBeNull().Number.ShouldBe(7);
        handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls?state=open&head=agent%2F1&sort=oldest&limit=50&page=1");
    }

    [Fact]
    public async Task Creating_marks_the_title_as_a_draft()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, ForgeAnswers.PullRequest(7, "agent/1"));
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");

        // Act
        var created = await new ForgejoPullRequestStore(connection).CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        created.IsDraft.ShouldBeTrue();
        handler.Requests.ShouldHaveSingleItem().Body.ShouldBe("""{"title":"WIP: Title","body":"Body","head":"agent/1","base":"main"}""");
    }

    [Fact]
    public async Task A_pull_request_that_the_instance_does_not_treat_as_a_draft_is_closed()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, ForgeAnswers.PullRequest(7, "agent/1", draft: false));
        handler.EnqueueJson(HttpStatusCode.Created, "{}");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        await create.ShouldThrow<InvalidOperationException>();
        handler.Requests[1].Method.ShouldBe(HttpMethod.Patch);
        handler.Requests[1].Body.ShouldBe("""{"state":"closed"}""");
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
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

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
        answers.EnqueueJson(HttpStatusCode.Created, "{}");
        using var handler = new CancelOnPatchHandler(answers, caller);
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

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
        handler.EnqueueJson(HttpStatusCode.Created, "{}");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

        // Act
        Func<Task> create = async () => await store.CreateDraft(new RepositoryPullRequestDraft("Title", "Body", "agent/1", "main"), TestContext.Current.CancellationToken);

        // Assert
        await create.ShouldThrow<InvalidOperationException>();
        handler.Requests.Count.ShouldBe(2);
        handler.Requests[1].PathAndQuery.ShouldEndWith("/repos/owner/name/pulls/7", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_that_is_too_long_fails_instead_of_leaving_entries_out()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        for (var page = 1; page <= 101; page++)
        {
            handler.Enqueue(LinkedPages.Counted($"[{ForgeAnswers.PullRequest(page, "other")}]", 1_000));
        }

        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoPullRequestStore(connection);

        // Act
        Func<Task> read = async () => await store.FindOpen("agent/1", TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<InvalidOperationException>();
        handler.Requests.Count.ShouldBeLessThan(102);
    }
}
