using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Guards how the GitHub issue store reads, labels and comments on issues.</summary>
public sealed class GitHubIssueStoreTests
{
    private const string FirstPage = "/repos/owner/name/issues?state=open&labels=agent%3A%20ready&sort=created&direction=asc&per_page=50&page=1";

    [Fact]
    public async Task Listing_reads_the_labelled_issues_and_leaves_out_pull_requests()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $"[{ForgeAnswers.Issue(4)}, {ForgeAnswers.Issue(5, extra: """, "pull_request": { "url": "u" }""")}]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        var issue = issues.ShouldHaveSingleItem();
        issue.Number.ShouldBe(4);
        issue.Title.ShouldBe("Title 4");
        issue.Body.ShouldBe("Body");
        issue.Author.ShouldBe("octocat");
        issue.IsOpen.ShouldBeTrue();
        issue.HasLabel("Agent: Ready").ShouldBeTrue();
        issue.Address.ShouldBe(new Uri("https://github.com/owner/name/issues/4"));
        handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe(FirstPage);
    }

    [Fact]
    public async Task Listing_reads_the_next_page_after_a_full_one()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "[" + string.Join(',', Enumerable.Range(1, 50).Select(static number => ForgeAnswers.Issue(number))) + "]");
        handler.EnqueueJson(HttpStatusCode.OK, $"[{ForgeAnswers.Issue(51)}]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        issues.Count.ShouldBe(51);
        handler.Requests[1].PathAndQuery.ShouldEndWith("&page=2", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Listing_again_sends_the_entity_tag_and_reuses_the_answer_that_did_not_change()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        var first = HttpResponseFactory.Json($"[{ForgeAnswers.Issue(4)}]");
        first.Headers.ETag = new EntityTagHeaderValue("\"abc\"", isWeak: true);
        handler.Enqueue(first);
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.NotModified));
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);
        await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldHaveSingleItem().Number.ShouldBe(4);
        handler.Requests[1].Message.Headers.IfNoneMatch.ToString().ShouldBe("W/\"abc\"");
    }

    [Fact]
    public async Task Finding_returns_nothing_for_a_missing_issue_and_for_a_pull_request()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, ForgeAnswers.Issue(5, extra: """, "pull_request": { "url": "u" }"""));
        handler.EnqueueJson(HttpStatusCode.OK, ForgeAnswers.ClosedIssueWithoutAuthor(6));
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        var missing = await store.Find(4, TestContext.Current.CancellationToken);
        var pullRequest = await store.Find(5, TestContext.Current.CancellationToken);
        var closed = await store.Find(6, TestContext.Current.CancellationToken);

        // Assert
        missing.ShouldBeNull();
        pullRequest.ShouldBeNull();
        closed.ShouldNotBeNull().IsOpen.ShouldBeFalse();
        closed.Author.ShouldBeEmpty();
        closed.Body.ShouldBeEmpty();
    }

    [Fact]
    public async Task Comments_and_labels_are_sent_to_the_issue()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, """[{ "name": "agent: working" }]""");
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        await store.Comment(4, "Working on it.", TestContext.Current.CancellationToken);
        await store.AddLabel(4, "agent: working", TestContext.Current.CancellationToken);
        await store.RemoveLabel(4, "agent: ready", TestContext.Current.CancellationToken);

        // Assert
        handler.Requests.Select(static request => $"{request.Method} {request.PathAndQuery} {request.Body}".TrimEnd()).ShouldBe(
        [
            """POST /repos/owner/name/issues/4/comments {"body":"Working on it."}""",
            """POST /repos/owner/name/issues/4/labels {"labels":["agent: working"]}""",
            "DELETE /repos/owner/name/issues/4/labels/agent%3A%20ready",
        ]);
    }

    [Fact]
    public async Task Removing_a_label_that_the_issue_does_not_have_succeeds_and_a_missing_issue_fails()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, ForgeAnswers.Issue(4, label: "other"));
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        await store.RemoveLabel(4, "agent: ready", TestContext.Current.CancellationToken);
        Func<Task> missing = async () => await store.RemoveLabel(5, "agent: ready", TestContext.Current.CancellationToken);

        // Assert
        var missingException = await missing.ShouldThrow<InvalidOperationException>();
        missingException.Message.ShouldContain("404", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a,b")]
    [InlineData("..")]
    public async Task A_label_that_would_change_the_request_is_refused(string label)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        Func<Task> list = async () => await store.ListOpen(label, TestContext.Current.CancellationToken);
        Func<Task> remove = async () => await store.RemoveLabel(4, label, TestContext.Current.CancellationToken);

        // Assert
        await list.ShouldThrow<ArgumentException>();
        await remove.ShouldThrow<ArgumentException>();
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{ "message": "response-secret" }""", "GitHub issues failed with HTTP 403.")]
    [InlineData(HttpStatusCode.OK, """[{ "number": "response-secret" }]""", "GitHub issues returned an invalid response.")]
    [InlineData(HttpStatusCode.OK, "{}", "GitHub issues returned an invalid response.")]
    [InlineData(HttpStatusCode.OK, "response-secret", "GitHub issues returned an invalid response.")]
    public async Task A_failure_names_the_status_and_never_the_answer(HttpStatusCode status, string answer, string message)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(status, answer);
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        Func<Task> list = async () => await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        var statusException = await list.ShouldThrow<InvalidOperationException>();
        statusException.Message.ShouldBe(message);
    }

    [Fact]
    public async Task Every_page_keeps_its_own_entity_tag()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(ForgeAnswers.TaggedPage("first", Enumerable.Range(1, 50)));
        handler.Enqueue(ForgeAnswers.TaggedPage("second", [51]));
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.NotModified));
        handler.Enqueue(ForgeAnswers.TaggedPage("changed", [51, 52]));
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);
        await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        issues.Select(static issue => issue.Number).ShouldBe(Enumerable.Range(1, 52).Select(static number => (long)number));
        handler.Requests[2].Message.Headers.IfNoneMatch.ToString().ShouldBe("\"first\"");
        handler.Requests[3].Message.Headers.IfNoneMatch.ToString().ShouldBe("\"second\"");
    }

    [Fact]
    public async Task A_page_that_the_list_no_longer_reaches_is_forgotten()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(ForgeAnswers.TaggedPage("first", Enumerable.Range(1, 50)));
        handler.Enqueue(ForgeAnswers.TaggedPage("second", [51]));
        handler.Enqueue(ForgeAnswers.TaggedPage("short", [1]));
        handler.Enqueue(ForgeAnswers.TaggedPage("long", Enumerable.Range(1, 50)));
        handler.Enqueue(ForgeAnswers.TaggedPage("again", [51]));
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        for (var poll = 0; poll < 3; poll++)
        {
            await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);
        }

        // Assert
        handler.Requests[4].Message.Headers.IfNoneMatch.ShouldBeEmpty();
    }

    [Fact]
    public async Task Listing_leaves_out_an_issue_that_is_closed_or_lacks_the_label()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, $"[{ForgeAnswers.Issue(4, "other")}, {ForgeAnswers.Issue(5).Replace("\"open\"", "\"closed\"", StringComparison.Ordinal)}]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        var issues = await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        issues.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_list_that_is_too_long_fails_instead_of_leaving_issues_out()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        for (var page = 0; page < 100; page++)
        {
            handler.Enqueue(ForgeAnswers.TaggedPage("page", Enumerable.Range(1, 50)));
        }

        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        Func<Task> list = async () => await store.ListOpen("agent: ready", TestContext.Current.CancellationToken);

        // Assert
        var pagingException = await list.ShouldThrow<InvalidOperationException>();
        pagingException.Message.ShouldBe("GitHub issues of owner/name with the label agent: ready span more than 100 pages.");
    }

    [Fact]
    public async Task A_caller_that_stops_gets_its_own_cancellation()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        using var client = new HttpClient(handler);
        using var connection = new GitHubConnection(client);
        var store = new GitHubIssueStore("owner/name", connection);

        // Act
        Func<Task> list = async () => await store.ListOpen("agent: ready", caller.Token);

        // Assert
        var cancellation = await list.ShouldThrow<OperationCanceledException>();
        cancellation.CancellationToken.ShouldBe(caller.Token);
    }
}
