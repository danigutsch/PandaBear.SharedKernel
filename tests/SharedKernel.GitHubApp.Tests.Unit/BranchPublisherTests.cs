using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests the replay of commits through createCommitOnBranch.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class BranchPublisherTests
{
    private static readonly BranchTarget Target = BranchTarget.Create("o/r", "feature/x");

    [Fact]
    public async Task A_missing_branch_is_created_at_the_base_and_each_commit_names_the_previous_head()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub();
        using var client = github.CreateClient();
        PlannedCommit[] commits =
        [
            new("l1", "feat: one", "Body one.\n\nCo-authored-by: A <a@example.com>", [new FileChange("a.txt", "blob-a"), new FileChange("old.txt", null)]),
            new("l2", "feat: two", null, [new FileChange("b.bin", "blob-b")]),
        ];

        // Act
        var published = await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (blob, _) => Task.FromResult(blob == "blob-a" ? "hello"u8.ToArray() : new byte[] { 0, 255, 1 }), ct);

        // Assert
        published.ShouldBe([new PublishedCommit("l1", FakeGitHub.RemoteOid(0)), new PublishedCommit("l2", FakeGitHub.RemoteOid(1))]);
        var created = github.Calls(HttpMethod.Post, "/repos/o/r/git/refs").ShouldHaveSingleItem();
        using var refBody = JsonDocument.Parse(created.Body!);
        refBody.RootElement.GetProperty("ref").GetString().ShouldBe("refs/heads/feature/x");
        refBody.RootElement.GetProperty("sha").GetString().ShouldBe(FakeGitHub.BaseOid);
        var mutations = github.Calls(HttpMethod.Post, "/graphql");
        mutations.Count.ShouldBe(2);
        using var first = JsonDocument.Parse(mutations[0].Body!);
        using var second = JsonDocument.Parse(mutations[1].Body!);
        var firstInput = first.RootElement.GetProperty("variables").GetProperty("input");
        var secondInput = second.RootElement.GetProperty("variables").GetProperty("input");
        firstInput.GetProperty("expectedHeadOid").GetString().ShouldBe(FakeGitHub.BaseOid);
        secondInput.GetProperty("expectedHeadOid").GetString().ShouldBe(FakeGitHub.RemoteOid(0));
        firstInput.GetProperty("branch").GetProperty("repositoryNameWithOwner").GetString().ShouldBe("o/r");
        firstInput.GetProperty("branch").GetProperty("branchName").GetString().ShouldBe("feature/x");
        firstInput.GetProperty("message").GetProperty("headline").GetString().ShouldBe("feat: one");
        firstInput.GetProperty("message").GetProperty("body").GetString().ShouldContain("Co-authored-by: A", StringComparison.Ordinal);
        firstInput.GetProperty("fileChanges").GetProperty("additions")[0].GetProperty("contents").GetString().ShouldBe(Convert.ToBase64String("hello"u8));
        firstInput.GetProperty("fileChanges").GetProperty("deletions")[0].GetProperty("path").GetString().ShouldBe("old.txt");
        secondInput.GetProperty("message").TryGetProperty("body", out _).ShouldBeFalse();
        secondInput.GetProperty("fileChanges").GetProperty("additions")[0].GetProperty("contents").GetString().ShouldBe(Convert.ToBase64String(new byte[] { 0, 255, 1 }));
        foreach (var name in new[] { "author", "committer", "signature" })
        {
            firstInput.TryGetProperty(name, out _).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task A_branch_at_the_base_is_used_without_creating_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { BranchHead = FakeGitHub.BaseOid };
        using var client = github.CreateClient();
        PlannedCommit[] commits = [new("l1", "feat: one", null, [new FileChange("a.txt", "blob")])];

        // Act
        var published = await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);

        // Assert
        published.ShouldHaveSingleItem();
        github.Calls(HttpMethod.Post, "/repos/o/r/git/refs").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_branch_elsewhere_is_refused_before_any_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { BranchHead = new string('d', 40) };
        using var client = github.CreateClient();
        PlannedCommit[] commits = [new("l1", "feat: one", null, [new FileChange("a.txt", "blob")])];

        // Act
        Func<Task> publish = async () => await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);
        var exception = await publish.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("not at the base commit", StringComparison.Ordinal);
        github.Calls(HttpMethod.Post, "/graphql").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stale_head_stops_the_run_and_reports_the_published_commits()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { FailCommit = 1 };
        using var client = github.CreateClient();
        PlannedCommit[] commits =
        [
            new("l1", "feat: one", null, [new FileChange("a.txt", "blob")]),
            new("l2", "feat: two", null, [new FileChange("b.txt", "blob")]),
            new("l3", "feat: three", null, [new FileChange("c.txt", "blob")]),
        ];

        // Act
        Func<Task> publish = async () => await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);
        var exception = await publish.ShouldThrow<PublishFailedException>();

        // Assert
        exception.Published.ShouldBe([new PublishedCommit("l1", FakeGitHub.RemoteOid(0))]);
        exception.Message.ShouldContain("1 of 3 commits were published", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("Head branch was modified", StringComparison.Ordinal);
        github.Calls(HttpMethod.Post, "/graphql").Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("""{"errors":[{"type":"STALE_DATA","message":"ghs_secrettoken"},{"type":"STALE_DATA"},{"extensions":{"code":"FORBIDDEN"}}]}""", "rejected the commit l1 with STALE_DATA, FORBIDDEN.")]
    [InlineData("""{"errors":[{"type":"ghs_secrettoken leaked"},{"type":5},{"message":"ghs_secrettoken"}]}""", "rejected the commit l1 without an error type.")]
    [InlineData("""{"errors":"ghs_secrettoken"}""", "rejected the commit l1 without an error type.")]
    [InlineData("""{"data":{"createCommitOnBranch":null,"note":"ghs_secrettoken"}}""", "returned no commit id for the commit l1.")]
    public async Task A_rejected_commit_reports_the_error_types_and_never_the_answer(string answer, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { FailCommit = 0, FailedCommitAnswer = answer, BranchHead = FakeGitHub.BaseOid };
        using var client = github.CreateClient();
        PlannedCommit[] commits = [new("l1", "feat: one", null, [new FileChange("a.txt", "blob")])];

        // Act
        Func<Task> publish = async () => await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);
        var exception = await publish.ShouldThrow<PublishFailedException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("workflows", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("deleted", StringComparison.Ordinal);
        github.BranchRemovals().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rejected_workflow_commit_names_the_workflows_permission()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { FailCommit = 1, FailedCommitAnswer = """{"errors":[{"type":"FORBIDDEN"}]}""" };
        using var client = github.CreateClient();
        PlannedCommit[] commits =
        [
            new("l1", "feat: one", null, [new FileChange("docs/.github/workflows/a.yml", "blob")]),
            new("l2", "ci: two", null, [new FileChange(".github/workflows/ci.yml", null)]),
        ];

        // Act
        Func<Task> publish = async () => await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);
        var exception = await publish.ShouldThrow<PublishFailedException>();

        // Assert
        commits.Select(static commit => commit.ChangesWorkflows).ShouldBe([false, true]);
        exception.Message.ShouldContain("commit l2 with FORBIDDEN.", StringComparison.Ordinal);
        exception.Message.ShouldContain("only with the workflows permission", StringComparison.Ordinal);
        github.BranchRemovals().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_created_branch_still_at_the_base_is_deleted_when_no_commit_was_published()
    {
        // Arrange
        var github = new FakeGitHub { FailCommit = 0 };

        // Act
        var exception = await FirstCommitFailure.Publish(github);

        // Assert
        exception.Published.ShouldBeEmpty();
        exception.Message.ShouldContain("0 of 1 commits were published before the failure. The branch feature/x, which this run created, was deleted.", StringComparison.Ordinal);
        var removal = github.BranchRemovals().ShouldHaveSingleItem();
        removal.Message.Headers.Authorization!.Parameter.ShouldBe(FakeGitHub.Secret);
        using var body = JsonDocument.Parse(removal.Body!);
        var input = body.RootElement.GetProperty("variables").GetProperty("input");
        input.GetProperty("repositoryId").GetString().ShouldBe("R_1");
        var update = input.GetProperty("refUpdates")[0];
        update.GetProperty("name").GetString().ShouldBe("refs/heads/feature/x");
        update.GetProperty("beforeOid").GetString().ShouldBe(FakeGitHub.BaseOid);
        update.GetProperty("afterOid").GetString().ShouldBe(new string('0', 40));
        update.TryGetProperty("force", out _).ShouldBeFalse();
        github.Calls(HttpMethod.Delete, "/repos/").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"errors":[{"type":"UNPROCESSABLE","message":"ghs_secrettoken moved"}],"data":{"updateRefs":null}}""", "was left in place: GitHub did not delete it at the base commit and answered with UNPROCESSABLE; it holds another commit")]
    [InlineData("""{"data":{"updateRefs":null,"note":"ghs_secrettoken"}}""", "was left in place: GitHub did not confirm that it deleted the branch.")]
    public async Task A_created_branch_that_moved_or_whose_state_is_unknown_is_left_and_reported(string answer, string expected)
    {
        // Arrange
        var github = new FakeGitHub { FailCommit = 0, UpdateRefsAnswer = answer };

        // Act
        var exception = await FirstCommitFailure.Publish(github);

        // Assert
        exception.Message.ShouldContain("with STALE_DATA.", StringComparison.Ordinal);
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("was deleted", StringComparison.Ordinal);
        github.Calls(HttpMethod.Delete, "/repos/").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_removal_or_an_unknown_repository_leaves_the_branch_and_is_reported()
    {
        // Arrange
        var refusing = new FakeGitHub { FailCommit = 0, UpdateRefsStatus = HttpStatusCode.Forbidden, UpdateRefsAnswer = $$"""{"message":"{{FakeGitHub.Secret}}"}""" };
        var unknown = new FakeGitHub { FailCommit = 0, RepositoryIdAnswer = """{"data":{"repository":null}}""" };

        // Act
        var refused = await FirstCommitFailure.Publish(refusing);
        var withoutRepository = await FirstCommitFailure.Publish(unknown);

        // Assert
        refused.Message.ShouldContain("was left in place: GitHub branch removal failed with HTTP 403.", StringComparison.Ordinal);
        refused.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        refused.StatusCode.ShouldBeNull();
        withoutRepository.Message.ShouldContain("was left in place: GitHub did not return the repository, so the branch was not deleted.", StringComparison.Ordinal);
        unknown.BranchRemovals().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_branch_creation_is_reported_by_status_code()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var github = new FakeGitHub { RefStatus = HttpStatusCode.UnprocessableEntity };
        using var client = github.CreateClient();
        PlannedCommit[] commits = [new("l1", "feat: one", null, [new FileChange("a.txt", "blob")])];

        // Act
        Func<Task> publish = async () => await new BranchPublisher(client, FakeGitHub.Secret, Target).Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), ct);
        var exception = await publish.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("HTTP 422", StringComparison.Ordinal);
        exception.Message.ShouldContain("the base commit is not on the remote", StringComparison.Ordinal);
    }

    [Fact]
    public void The_token_and_the_arguments_are_required()
    {
        // Arrange
        using var client = new FakeGitHub().CreateClient();

        // Act
        Action empty = () => _ = new BranchPublisher(client, " ", Target);

        // Assert
        empty.ShouldThrow<ArgumentException>();
    }
}
