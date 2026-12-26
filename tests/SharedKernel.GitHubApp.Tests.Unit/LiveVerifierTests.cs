using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests the live verification of the App's commits.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class LiveVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 30, 5, TimeSpan.Zero);

    [Fact]
    public async Task A_run_with_signed_commits_passes_and_deletes_the_branch()
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();

        // Act
        var result = await new LiveVerifier(client, FakeGitHub.Secret, "o/r").Run(Now, keep: false, TestContext.Current.CancellationToken);

        // Assert
        result.Passed.ShouldBeTrue();
        result.Branch.ShouldBe("proof/github-app-20261223-103005");
        result.Commits.Count.ShouldBe(3);
        result.Commits[2].Oid.ShouldBe(FakeGitHub.MergeOid);
        var merge = github.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldHaveSingleItem();
        using var sent = JsonDocument.Parse(merge.Body!);
        sent.RootElement.GetProperty("base").GetString().ShouldBe("proof/github-app-20261223-103005");
        sent.RootElement.GetProperty("head").GetString().ShouldBe(FakeGitHub.RemoteOid(2));
        github.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/proof/github-app-side-20261223-103005").ShouldHaveSingleItem();
        result.Commits.ShouldNotContain(commit => !commit.CoAuthorListed);
        var deletion = github.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/proof/github-app-20261223-103005").ShouldHaveSingleItem();
        deletion.Method.ShouldBe(HttpMethod.Delete);
        var mutations = github.Calls(HttpMethod.Post, "/graphql").Where(call => call.Body!.Contains("createCommitOnBranch", StringComparison.Ordinal)).ToArray();
        using var first = JsonDocument.Parse(mutations[0].Body!);
        var input = first.RootElement.GetProperty("variables").GetProperty("input");
        input.GetProperty("message").GetProperty("body").GetString().ShouldContain("Co-authored-by:", StringComparison.Ordinal);
        input.GetProperty("expectedHeadOid").GetString().ShouldBe(FakeGitHub.BaseOid);
        using var second = JsonDocument.Parse(mutations[1].Body!);
        var rename = second.RootElement.GetProperty("variables").GetProperty("input").GetProperty("fileChanges");
        rename.GetProperty("additions")[0].GetProperty("path").GetString().ShouldContain("two.txt", StringComparison.Ordinal);
        rename.GetProperty("deletions")[0].GetProperty("path").GetString().ShouldContain("one.txt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unverified_signature_does_not_pass_and_names_what_differs()
    {
        // Arrange
        var github = new FakeGitHub { Signed = false, CoAuthorListed = false };
        using var client = github.CreateClient();

        // Act
        var result = await new LiveVerifier(client, FakeGitHub.Secret, "o/r").Run(Now, keep: false, TestContext.Current.CancellationToken);

        // Assert
        result.Passed.ShouldBeFalse();
        result.Differences.Count.ShouldBe(3);
        result.Differences[0].ShouldContain("state=UNSIGNED", StringComparison.Ordinal);
        result.Commits.ShouldNotContain(commit => commit.CoAuthorListed);
    }

    [Fact]
    public async Task A_failure_between_the_commits_still_deletes_the_branch()
    {
        // Arrange
        var github = new FakeGitHub { FailCommit = 1 };
        using var client = github.CreateClient();
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<PublishFailedException>();

        // Assert
        exception.Published.ShouldHaveSingleItem();
        github.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/proof/").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_refused_merge_deletes_both_branches()
    {
        // Arrange
        var github = new FakeGitHub { MergeStatus = HttpStatusCode.Conflict };
        using var client = github.CreateClient();
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("without a conflict", StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        github.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/proof/").Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_merge_that_reports_nothing_to_merge_is_an_error()
    {
        // Arrange
        var github = new FakeGitHub { MergeStatus = HttpStatusCode.NoContent };
        using var client = github.CreateClient();
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("nothing to merge", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("createCommitOnBranch", 1)]
    [InlineData("/merges", 2)]
    public async Task A_run_that_is_canceled_after_a_branch_exists_still_deletes_every_branch_it_created(string canceledAt, int deletions)
    {
        // Arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var github = new FakeGitHub
        {
            OnRequest = request =>
            {
                if (request.Method != HttpMethod.Delete && (request.PathAndQuery.EndsWith(canceledAt, StringComparison.Ordinal) || (request.Body?.Contains(canceledAt, StringComparison.Ordinal) ?? false)))
                {
                    cancellation.Cancel();
                }
            },
        };
        using var guard = new CanceledRequestGuard(github.Handler);
        using var client = new HttpClient(guard, disposeHandler: false);
        client.DefaultRequestHeaders.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue("tests", "1"));
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, cancellation.Token);
        await run.ShouldThrow<OperationCanceledException>();

        // Assert
        github.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/proof/").Count.ShouldBe(deletions);
    }

    [Fact]
    public void The_cleanup_of_a_canceled_run_is_bounded_by_four_requests()
    {
        // Arrange
        var request = TimeSpan.FromSeconds(30);

        // Act
        var bound = LiveVerifier.CleanupTime;

        // Assert
        bound.ShouldBe(request * 4);
    }

    [Fact]
    public async Task Keep_leaves_the_branch_in_place()
    {
        // Arrange
        var github = new FakeGitHub();
        using var client = github.CreateClient();

        // Act
        var result = await new LiveVerifier(client, FakeGitHub.Secret, "o/r").Run(Now, keep: true, TestContext.Current.CancellationToken);

        // Assert
        result.BranchKept.ShouldBeTrue();
        result.SideBranch.ShouldBe("proof/github-app-side-20261223-103005");
        github.Calls(HttpMethod.Delete, "/repos/").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_repository_without_a_default_branch_commit_is_an_error()
    {
        // Arrange
        var github = new FakeGitHub { DefaultBranchTip = string.Empty };
        using var client = github.CreateClient();
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("no default branch", StringComparison.Ordinal);
        github.Calls(HttpMethod.Delete, "/repos/").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rejected_query_reports_the_error_types()
    {
        // Arrange
        using var client = new HttpClient(new RecordingHttpMessageHandler(static _ => HttpResponseFactory.Json("""{"errors":[{"type":"NOT_FOUND","message":"ghs_secrettoken"}]}""")));
        var verifier = new LiveVerifier(client, FakeGitHub.Secret, "o/r");

        // Act
        Func<Task> run = async () => await verifier.Run(Now, keep: false, TestContext.Current.CancellationToken);
        var exception = await run.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldBe("GitHub rejected the verification query with NOT_FOUND.");
    }

    [Fact]
    public void Commit_facts_name_each_difference()
    {
        // Arrange
        var facts = new CommitFacts("abc", "NONE", false, false, null, "someone", "A", "a@example.com", false);

        // Act
        var differences = facts.Differences();

        // Assert
        differences.Count.ShouldBe(3);
        new CommitFacts("abc", "VALID", true, true, "web-flow", null, "GitHub", "noreply@github.com", true).Differences().ShouldHaveSingleItem().ShouldContain("author", StringComparison.Ordinal);
    }

    [Fact]
    public void A_verification_without_commits_does_not_pass()
    {
        // Act
        var result = new LiveVerification("proof/x", false, []);

        // Assert
        result.Passed.ShouldBeFalse();
    }
}
