using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>add-commit</c> command against a local bare repository.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class AddCommitCommandTests
{
    [Fact]
    public async Task Hooks_that_the_remote_branch_published_do_not_run()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        await scenario.PublishHooksOnTheBranch();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        scenario.BranchHookRan.ShouldBeFalse();
    }

    [Fact]
    public async Task Force_adds_the_commit_on_top_of_the_remote_branch_and_leaves_nothing_behind()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        var before = await scenario.LocalState();
        var oldTip = await scenario.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.RemoteHistory();
        history[1].ShouldBe(oldTip);
        result.Output.ShouldContain($"added {commit} as {history[0]}\n", StringComparison.Ordinal);
        result.Output.ShouldContain("signature: none\n", StringComparison.Ordinal);
        var workflow = await scenario.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: pull_request");
        var after = await scenario.LocalState();
        after.ShouldBe(before);
        scenario.CreatedWorktree().ShouldNotExistAsDirectory();
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Several_commits_are_added_in_the_given_order_with_one_push()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var first = await scenario.CommitWorkflow();
        var second = await scenario.Commit(".github/dependabot.yml", "version: 2\n");
        var oldTip = await scenario.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", first, "--commit", second, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.RemoteHistory();
        history[2].ShouldBe(oldTip);
        result.Output.ShouldContain($"added {first} as {history[1]}\n", StringComparison.Ordinal);
        result.Output.ShouldContain($"added {second} as {history[0]}\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GOODSIG 1234567890ABCDEF Test Signer\\n[GNUPG:] TRUST_FULLY 0 pgp", "good, by Test Signer")]
    [InlineData("GOODSIG 1234567890ABCDEF Test Signer", "good, of unknown validity, by Test Signer")]
    [InlineData("BADSIG 1234567890ABCDEF Test Signer", "bad, by Test Signer")]
    [InlineData("EXPKEYSIG 1234567890ABCDEF Test Signer", "expired, by Test Signer")]
    [InlineData("REVKEYSIG 1234567890ABCDEF Test Signer", "made by a revoked key, by Test Signer")]
    [InlineData("ERRSIG 1234567890ABCDEF 1 8 00 0 9", "present, but this machine cannot verify it")]
    public async Task The_commit_is_signed_as_the_maintainer_configured_and_the_status_is_printed(string status, string expected)
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        await scenario.SignCommits(status);

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain($"signature: {expected}\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_lists_the_files_and_changes_nothing()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        var oldTip = await scenario.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("  .github/workflows/ci.yml\n", StringComparison.Ordinal);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        var tip = await scenario.RemoteTip();
        tip.ShouldBe(oldTip);
        scenario.HasCreatedWorktree.ShouldBeFalse();
    }

    [Fact]
    public async Task A_commit_outside_the_allowed_directory_is_refused_unless_allowed()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Commit("src.txt", "s\n");
        var oldTip = await scenario.RemoteTip();

        // Act
        var refused = await scenario.AddCommit("--commit", commit, "--force");
        var tipAfterRefusal = await scenario.RemoteTip();
        var worktreeAfterRefusal = scenario.HasCreatedWorktree;
        var allowed = await scenario.AddCommit("--commit", commit, "--allow-outside-github", "--force");

        // Assert
        refused.ExitCode.ShouldBe(78, refused.Error);
        refused.Error.ShouldContain("'src.txt'", StringComparison.Ordinal);
        refused.Error.ShouldContain("--allow-outside-github", StringComparison.Ordinal);
        tipAfterRefusal.ShouldBe(oldTip);
        worktreeAfterRefusal.ShouldBeFalse();
        allowed.ExitCode.ShouldBe(0, allowed.Error);
        var added = await scenario.RemoteFile("src.txt");
        added.ShouldBe("s");
    }

    [Fact]
    public async Task A_conflict_is_refused_and_leaves_no_worktree()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        await scenario.PublishConflictingWorkflow();
        var commit = await scenario.CommitWorkflow();
        var before = await scenario.LocalState();
        var oldTip = await scenario.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("conflicts with origin/feature/a in '.github/workflows/ci.yml'", StringComparison.Ordinal);
        var tip = await scenario.RemoteTip();
        tip.ShouldBe(oldTip);
        var after = await scenario.LocalState();
        after.ShouldBe(before);
        scenario.CreatedWorktree().ShouldNotExistAsDirectory();
    }

    [Fact]
    public async Task A_commit_that_the_branch_already_has_is_refused_and_leaves_no_worktree()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        var before = await scenario.LocalState();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        var after = await scenario.LocalState();
        after.ShouldBe(before);
        scenario.CreatedWorktree().ShouldNotExistAsDirectory();
    }

    [Fact]
    public async Task A_worktree_that_cannot_be_created_leaves_no_registration()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        scenario.FailTheWorktreeCreation();
        var commit = await scenario.CommitWorkflow();
        var before = await scenario.LocalState();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git worktree failed", StringComparison.Ordinal);
        var after = await scenario.LocalState();
        after.ShouldBe(before);
        scenario.CreatedWorktree().ShouldNotExistAsDirectory();
    }

    [Fact]
    public async Task A_push_that_is_not_a_fast_forward_is_refused_and_keeps_the_other_commit()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        await scenario.MoveTheBranchAfterTheFetch();
        var commit = await scenario.CommitWorkflow();
        var before = await scenario.LocalState();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git push failed", StringComparison.Ordinal);
        result.Error.ShouldContain("rejected", StringComparison.Ordinal);
        var workflow = await scenario.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: schedule");
        var after = await scenario.LocalState();
        after.ShouldBe(before);
        scenario.CreatedWorktree().ShouldNotExistAsDirectory();
    }

    [Theory]
    [InlineData("--branch", "a..b", 78)]
    [InlineData("--remote", "ext::sh", 78)]
    [InlineData("--branch", "missing", 2)]
    [InlineData("--commit", "missing", 2)]
    public async Task An_invalid_or_unknown_name_is_refused_without_a_worktree(string option, string value, int expected)
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.CommitWorkflow();
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["--branch"] = AddCommitScenario.Branch, ["--commit"] = commit, ["--remote"] = "origin", [option] = value };

        // Act
        var result = await scenario.Tool.Run(["add-commit", .. values.SelectMany(static pair => new[] { pair.Key, pair.Value }), "--force"]);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        scenario.HasCreatedWorktree.ShouldBeFalse();
    }

    [Fact]
    public async Task A_commit_without_a_file_list_of_its_own_is_refused()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();

        // Act
        var result = await scenario.AddCommit("--commit", "HEAD", "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("a merge, a root commit or a commit without file changes", StringComparison.Ordinal);
        scenario.HasCreatedWorktree.ShouldBeFalse();
    }
}
