using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>Guards how the latest statuses of a commit are read through the Forgejo API.</summary>
public sealed class ForgejoCommitStatusesTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private const string Url = "https://forge.example/api/v1/repos/owner/name/commits/" + Commit + "/status?limit=50&page=";
    private const string NoStatuses = """{"state":"","sha":"","total_count":0,"statuses":null,"repository":null,"commit_url":"","url":""}""";

    [Fact]
    public async Task Reading_continues_until_the_total_count()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(Releases.Counted("""{"statuses":[{"id":1,"context":"a","status":"success"}]}""", 2));
        handler.Enqueue(Releases.Counted("""{"statuses":[{"id":2,"context":"b","status":"failure"}]}""", 2));
        using var statuses = TestCommitStatuses.Authenticated(handler);

        // Act
        var read = await statuses.Read(Commit, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe([new CommitStatus("a", "success"), new CommitStatus("b", "failure")]);
        handler.ShouldHaveRequested(Url + "1", Url + "2");
        handler.Requests[0].Message.Headers.Authorization.ShouldBe(new AuthenticationHeaderValue("token", "secret"));
    }

    [Fact]
    public async Task A_commit_without_statuses_has_an_empty_list()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, NoStatuses);
        using var statuses = TestCommitStatuses.Anonymous(handler);

        // Act
        var read = await statuses.Read(Commit, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBeEmpty();
        handler.ShouldHaveRequested(Url + "1");
        handler.Requests[0].Message.Headers.Authorization.ShouldBeNull();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"message":"not found"}""")]
    [InlineData("""{"statuses":[null]}""")]
    [InlineData("""{"statuses":[{"context":"a"}]}""")]
    [InlineData("""{"statuses":[{"context":"a","status":null}]}""")]
    [InlineData("""{"statuses":[{"status":"success"}]}""")]
    public async Task A_combined_status_that_is_not_valid_is_refused(string json)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, json);
        using var statuses = TestCommitStatuses.Anonymous(handler);
        Func<Task> read = async () => await statuses.Read(Commit, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldStartWith("GET " + Url + "1 returned a combined status that is not valid: ", StringComparison.Ordinal);
    }
}
