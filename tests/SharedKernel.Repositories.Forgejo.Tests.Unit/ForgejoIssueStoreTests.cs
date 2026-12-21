using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Repositories.Forgejo.Tests.Unit;

/// <summary>Guards how the Forgejo issue store reads, labels and comments on issues, and that it notices a label that Forgejo ignores.</summary>
public sealed class ForgejoIssueStoreTests
{
    private static readonly ProductInfoHeaderValue UserAgent = new("sharedkernel-test", "1.0");
    private static readonly Uri Server = new("https://forge.example");

    [Fact]
    public async Task Listing_leaves_out_the_issues_without_the_label_that_forgejo_adds_for_an_unknown_one()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(LinkedPages.Counted($"[{ForgeAnswers.Issue(1, "other")}, {ForgeAnswers.Issue(2)}]", 2));
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoIssueStore(connection);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldHaveSingleItem().Number.ShouldBe(2);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/api/v1/repos/owner/name/issues?state=open&type=issues&labels=agent%3A%20ready&sort=oldest&limit=50&page=1");
        request.Message.Headers.Authorization.ShouldBe(new AuthenticationHeaderValue("token", "secret"));
    }

    [Fact]
    public async Task Adding_a_label_that_forgejo_ignores_fails()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        handler.EnqueueJson(HttpStatusCode.OK, ForgeAnswers.Issue(2, "other"));
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoIssueStore(connection);

        // Act
        Func<Task> add = async () => await store.AddLabel(2, "agent: working", TestContext.Current.CancellationToken);

        // Assert
        var addException = await add.ShouldThrow<InvalidOperationException>();
        addException.Message.ShouldContain("agent: working", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comments_and_labels_are_sent_to_the_issue()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        handler.EnqueueJson(HttpStatusCode.OK, ForgeAnswers.Issue(2, "agent: working"));
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));
        handler.EnqueueJson(HttpStatusCode.UnprocessableEntity, "{}");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoIssueStore(connection);

        // Act
        await store.Comment(2, "Working on it.", TestContext.Current.CancellationToken);
        await store.AddLabel(2, "agent: working", TestContext.Current.CancellationToken);
        await store.RemoveLabel(2, "agent: ready", TestContext.Current.CancellationToken);
        await store.RemoveLabel(2, "unknown", TestContext.Current.CancellationToken);

        // Assert
        handler.Requests.Select(static request => $"{request.Method} {request.PathAndQuery} {request.Body}".TrimEnd()).ShouldBe(
        [
            """POST /api/v1/repos/owner/name/issues/2/comments {"body":"Working on it."}""",
            """POST /api/v1/repos/owner/name/issues/2/labels {"labels":["agent: working"]}""",
            "GET /api/v1/repos/owner/name/issues/2",
            "DELETE /api/v1/repos/owner/name/issues/2/labels/agent%3A%20ready",
            "DELETE /api/v1/repos/owner/name/issues/2/labels/unknown",
        ]);
    }

    [Fact]
    public async Task Finding_a_missing_issue_returns_nothing()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, null);

        // Act
        var issue = await new ForgejoIssueStore(connection).Find(9, TestContext.Current.CancellationToken);

        // Assert
        issue.ShouldBeNull();
    }

    [Fact]
    public async Task A_refused_request_names_the_status_and_never_the_answer()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Forbidden, """{ "message": "response-secret" }""");
        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoIssueStore(connection);

        // Act
        Func<Task> comment = async () => await store.Comment(2, "Hello", TestContext.Current.CancellationToken);

        // Assert
        var commentException = await comment.ShouldThrow<InvalidOperationException>();
        commentException.Message.ShouldBe("Forgejo issues failed with HTTP 403.");
    }

    [Fact]
    public async Task A_list_that_is_too_long_fails_instead_of_leaving_entries_out()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        for (var page = 1; page <= 101; page++)
        {
            handler.Enqueue(LinkedPages.Counted($"[{ForgeAnswers.Issue(page)}]", 1_000));
        }

        using var connection = new ForgejoConnection(handler, Server, "owner/name", UserAgent, "secret");
        var store = new ForgejoIssueStore(connection);

        // Act
        Func<Task> read = async () => await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<InvalidOperationException>();
        handler.Requests.Count.ShouldBeLessThan(102);
    }
}
