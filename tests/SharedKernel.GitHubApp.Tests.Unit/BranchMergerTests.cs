using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests the merge of one remote branch into another through the merges endpoint.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class BranchMergerTests
{
    private const string UpperTip = MergeScenario.UpperTip;
    private const string LowerTip = MergeScenario.LowerTip;

    [Fact]
    public async Task A_clean_merge_sends_the_commit_that_was_read_and_returns_the_merge_commit()
    {
        // Arrange
        var scenario = new MergeScenario();

        // Act
        var merged = await scenario.Merge();

        // Assert
        merged.ShouldBe(new MergedCommit(FakeGitHub.MergeOid, scenario.GitHub.MergeTree, Verified: true));
        var call = scenario.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldHaveSingleItem();
        call.Message.Headers.Authorization!.Parameter.ShouldBe(FakeGitHub.Secret);
        using var sent = JsonDocument.Parse(call.Body!);
        sent.RootElement.GetProperty("base").GetString().ShouldBe("upper");
        sent.RootElement.GetProperty("head").GetString().ShouldBe(LowerTip);
        sent.RootElement.GetProperty("commit_message").GetString().ShouldBe("Merge branch 'lower' into upper");
        sent.RootElement.EnumerateObject().Count().ShouldBe(3);
    }

    [Fact]
    public async Task An_unverified_merge_commit_is_returned_as_unverified()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.MergeVerified = false;

        // Act
        var merged = await scenario.Merge();

        // Assert
        merged.ShouldNotBeNull().Verified.ShouldBeFalse();
    }

    [Fact]
    public async Task Nothing_to_merge_returns_no_commit()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.MergeStatus = HttpStatusCode.NoContent;

        // Act
        var merged = await scenario.Merge();

        // Assert
        merged.ShouldBeNull();
    }

    [Theory]
    [InlineData("upper", "a111111111111111111111111111111111111111", LowerTip, "The remote branch upper is not at a111111111111111111111111111111111111111")]
    [InlineData("lower", UpperTip, "d111111111111111111111111111111111111111", "The remote branch lower is not at d111111111111111111111111111111111111111")]
    public async Task A_branch_at_another_commit_than_the_one_read_sends_no_merge(string moved, string branchTip, string fromTip, string expected)
    {
        // Arrange
        var scenario = new MergeScenario();

        // Act
        Func<Task> run = async () => await scenario.Merge(branchTip: branchTip, fromTip: fromTip);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldContain(moved, StringComparison.Ordinal);
        scenario.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldBeEmpty();
    }

    [Fact]
    public async Task Requiring_the_tips_reads_both_branches_and_sends_no_merge()
    {
        // Arrange
        var scenario = new MergeScenario();
        using var client = scenario.GitHub.CreateClient();
        var merger = new BranchMerger(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "upper"));

        // Act
        await merger.RequireTips("lower", UpperTip, LowerTip, TestContext.Current.CancellationToken);
        Func<Task> stale = async () => await merger.RequireTips("lower", UpperTip, UpperTip, TestContext.Current.CancellationToken);
        var exception = await stale.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("The remote branch lower is not at", StringComparison.Ordinal);
        scenario.GitHub.Calls(HttpMethod.Get, "/repos/o/r/git/ref/heads/").Count.ShouldBe(4);
        scenario.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_branch_that_does_not_exist_sends_no_merge()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.Heads.Remove("lower");

        // Act
        Func<Task> run = async () => await scenario.Merge();
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe("The remote branch lower does not exist.");
        scenario.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_branch_that_moved_during_the_merge_is_a_failure_that_names_the_merge_commit()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.MovedTip = "a999999999999999999999999999999999999999";

        // Act
        Func<Task> run = async () => await scenario.Merge();
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(FakeGitHub.MergeOid, StringComparison.Ordinal);
        exception.Message.ShouldContain("a branch moved during the merge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conflict_is_refused_without_repeating_the_answer()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.MergeStatus = HttpStatusCode.Conflict;

        // Act
        Func<Task> run = async () => await scenario.Merge();
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe("GitHub cannot merge lower into upper without a conflict, and this command resolves none.");
        exception.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        exception.Failure.ShouldBe(GitHubAppFailure.Other);
    }

    [Fact]
    public async Task A_refused_token_fails_without_the_token_in_the_message()
    {
        // Arrange
        var scenario = new MergeScenario();
        scenario.GitHub.Refusal = HttpStatusCode.Forbidden;

        // Act
        Func<Task> run = async () => await scenario.Merge();
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../lower")]
    [InlineData("lower?x=1")]
    [InlineData("")]
    public async Task A_source_that_is_no_plain_branch_name_sends_nothing(string from)
    {
        // Arrange
        var scenario = new MergeScenario();

        // Act
        Func<Task> run = async () => await scenario.Merge(from: from);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        scenario.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"parents":[]}""", "no id")]
    [InlineData("""{"sha":"e1 ghs_secrettoken","parents":[]}""", "no id")]
    [InlineData("""{"sha":"e000000000000000000000000000000000000000","parents":[]}""", "no tree")]
    [InlineData("""{"sha":"e000000000000000000000000000000000000000","commit":{"tree":{"sha":"ghs_secrettoken"}}}""", "no tree")]
    [InlineData("""{"sha":"e000000000000000000000000000000000000000","commit":{"tree":{"sha":"f000000000000000000000000000000000000000"}}}""", "a branch moved during the merge")]
    [InlineData("""{"sha":"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee","commit":{"tree":{"sha":"ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff"}}}""", "a branch moved during the merge")]
    [InlineData("""{"sha":"EEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE","commit":{"tree":{"sha":"f000000000000000000000000000000000000000"}}}""", "no id")]
    [InlineData("""{"sha":"e000000000000000000000000000000000000000","parents":[{"sha":"d000000000000000000000000000000000000000"},{"sha":"a000000000000000000000000000000000000000"}],"commit":{"tree":{"sha":"f000000000000000000000000000000000000000"}}}""", "a branch moved during the merge")]
    [InlineData("""{"sha":"e000000000000000000000000000000000000000","parents":[{"sha":"a000000000000000000000000000000000000000"},{"sha":"d000000000000000000000000000000000000000"},{"sha":"d000000000000000000000000000000000000000"}],"commit":{"tree":{"sha":"f000000000000000000000000000000000000000"}}}""", "a branch moved during the merge")]
    public async Task An_answer_without_the_facts_of_the_merge_commit_is_a_failure(string answer, string expected)
    {
        // Arrange
        using var client = new HttpClient(new RecordingHttpMessageHandler(request => request.Method == HttpMethod.Get
            ? HttpResponseFactory.Json($$$"""{"object":{"sha":"{{{(request.PathAndQuery.EndsWith("upper", StringComparison.Ordinal) ? UpperTip : LowerTip)}}}"}}""")
            : HttpResponseFactory.Json(answer, HttpStatusCode.Created)));
        client.DefaultRequestHeaders.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue("tests", "1"));
        var merger = new BranchMerger(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "upper"));

        // Act
        Func<Task> run = async () => await merger.Merge("lower", UpperTip, LowerTip, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        merger.Branch.ShouldBe("upper");
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }
}
