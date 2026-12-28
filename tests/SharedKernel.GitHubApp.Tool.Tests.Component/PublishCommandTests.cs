using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>publish</c> command against temporary Git repositories and a fake GitHub.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class PublishCommandTests
{
    [Fact]
    public async Task Preview_lists_commits_and_files_and_sends_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("feat: add a", StringComparison.Ordinal);
        result.Output.ShouldContain("  write  a.txt", StringComparison.Ordinal);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Force_publishes_each_commit_with_an_installation_token_and_reports_the_IDs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        var baseText = await repository.RunGit(["rev-parse", "HEAD"], ct);
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);
        await repository.Commit("b.txt", "b\n", "feat: add b", ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repository", "o/r", "--branch", "feature/a", "--base", baseText.Trim(), "--head", "HEAD", "--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("as " + FakeGitHub.RemoteOid(0), StringComparison.Ordinal);
        result.Output.ShouldContain("as " + FakeGitHub.RemoteOid(1), StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        tool.GitHub.Calls(HttpMethod.Post, "/graphql").Count.ShouldBe(2);
        tool.GitHub.Calls(HttpMethod.Post, "/graphql")[0].Message.Headers.Authorization!.Parameter.ShouldBe(FakeGitHub.Secret);
        tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldHaveSingleItem().Body.ShouldContain("\"repositories\":[\"r\"]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_merge_commit_fails_closed_before_any_request()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        var branchName = await repository.RunGit(["rev-parse", "--abbrev-ref", "HEAD"], ct);
        await repository.RunGit(["checkout", "-b", "side"], ct);
        await repository.Commit("s.txt", "s\n", "feat: side", ct);
        await repository.RunGit(["checkout", branchName.Trim()], ct);
        await repository.Commit("m.txt", "m\n", "feat: main", ct);
        await repository.RunGit(["merge", "--no-ff", "side", "-m", "merge"], ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~2", "--head", "HEAD", "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("merge commit", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stale_head_reports_the_published_commits_and_fails()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        tool.GitHub.FailCommit = 1;
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);
        await repository.Commit("b.txt", "b\n", "feat: add b", ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~2", "--head", "HEAD", "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("as " + FakeGitHub.RemoteOid(0), StringComparison.Ordinal);
        result.Error.ShouldContain("1 of 2 commits were published", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_warns_that_a_workflow_commit_needs_the_workflows_permission()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        await repository.Commit(".github/workflows/ci.yml", "on: push\n", "ci: add a workflow", ct);
        var workflowId = await repository.RunGit(["rev-parse", "HEAD"], ct);
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repository", "o/r", "--branch", "feature/a", "--base", "HEAD~2", "--head", "HEAD");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        result.Error.ShouldContain(".github/workflows/; GitHub accepts it only from a token with the workflows permission", StringComparison.Ordinal);
        result.Error.ShouldEndWith($"\ndotnet github-app add-commit --branch feature/a --commit {workflowId.Trim()}\n", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_workflow_commit_that_changes_other_files_names_the_flag_outside_the_printed_command()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        repository.WriteText("a.txt", "a\n");
        await repository.RunGit(["add", "a.txt"], ct);
        await repository.Commit(".github/workflows/ci.yml", "on: push\n", "ci: add a workflow", ct);
        var id = await repository.RunGit(["rev-parse", "HEAD"], ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repository", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Error.ShouldContain($"commit {id[..12]} also changes files outside .github/; add-commit accepts it only with --allow-outside-github", StringComparison.Ordinal);
        result.Error.ShouldEndWith($"\ndotnet github-app add-commit --branch feature/a --commit {id.Trim()}\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rejected_first_commit_reports_the_error_type_and_deletes_the_branch_it_created()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        tool.GitHub.FailCommit = 0;
        tool.GitHub.FailedCommitAnswer = """{"errors":[{"type":"FORBIDDEN","message":"Resource not accessible by integration"}]}""";
        await repository.Commit(".github/workflows/ci.yml", "on: push\n", "ci: add a workflow", ct);

        // Act
        var result = await tool.Run("publish", "--directory", tool.Credentials, "--repository", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("with FORBIDDEN.", StringComparison.Ordinal);
        result.Error.ShouldContain("only with the workflows permission", StringComparison.Ordinal);
        result.Error.ShouldContain("The branch feature/a, which this run created, was deleted.", StringComparison.Ordinal);
        result.Error.ShouldNotContain("Resource not accessible", StringComparison.Ordinal);
        tool.GitHub.BranchRemovals().ShouldHaveSingleItem().Body.ShouldContain("\"name\":\"refs/heads/feature/a\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_range_publishes_nothing_and_a_bad_branch_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();

        // Act
        var empty = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD", "--head", "HEAD", "--force");
        var bad = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "a..b", "--base", "HEAD", "--head", "HEAD", "--force");

        // Assert
        empty.ExitCode.ShouldBe(0);
        empty.Output.ShouldContain("nothing to publish", StringComparison.Ordinal);
        bad.ExitCode.ShouldBe(78);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
