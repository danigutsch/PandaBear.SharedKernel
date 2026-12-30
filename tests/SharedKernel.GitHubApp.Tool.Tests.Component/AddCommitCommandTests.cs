using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>add-commit</c> command against a local bare repository.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class AddCommitCommandTests
{
    [UnixTheory]
    [InlineData("GIT_CONFIG_COUNT", " 1")]
    [InlineData("GIT_CONFIG_PARAMETERS", "'include.path'='agent-config'")]
    [InlineData("GIT_CONFIG_GLOBAL", "/agent/gitconfig")]
    [InlineData("GIT_CONFIG_SYSTEM", "/agent/gitconfig")]
    [InlineData("GIT_COMMITTER_NAME", "agent-name")]
    [InlineData("GIT_COMMITTER_EMAIL", "agent@example.com")]
    public async Task A_signer_that_the_session_can_select_is_not_exchanged_for_the_person(string variable, string value)
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        var before = await scenario.Repository.RemoteTip();
        scenario.Tool.Variables[variable] = value;

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(78);
        result.Error.ShouldContain(variable, StringComparison.Ordinal);
        result.Error.ShouldNotContain(value, StringComparison.Ordinal);
        var after = await scenario.Repository.RemoteTip();
        after.ShouldBe(before);
    }

    [UnixFact]
    public async Task Hooks_that_the_remote_branch_published_do_not_run()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.PublishHooksOnTheBranch();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        scenario.Repository.BranchProgramRan.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("filter=own", "filter.own.clean", "./tools/run")]
    [InlineData("filter=own", "filter.own.smudge", "./tools/run")]
    [InlineData("merge=own", "merge.own.driver", "./tools/run %O %A %B")]
    [InlineData("text", "core.fsmonitor", "./tools/run")]
    public async Task A_program_that_the_remote_branch_published_does_not_run(string attribute, string key, string command)
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitSharedFile();
        await scenario.Repository.PublishProgramOnTheBranch(attribute, key, command);

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        scenario.Repository.BranchProgramRan.ShouldBeFalse();
        result.ExitCode.ShouldBe(0, result.Error);
        var merged = await scenario.Repository.RemoteFile(".github/shared.yml");
        merged.ShouldBe("A\nb\nc\nd\nE");
    }

    [UnixFact]
    public async Task Only_the_fetch_and_push_hooks_of_the_maintainer_run()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        scenario.Repository.InstallMaintainerHooks();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        scenario.Repository.MaintainerHooksThatRan().ShouldBe(["pre-push", "reference-transaction"]);
    }

    [Fact]
    public async Task The_author_and_the_message_are_kept_and_the_maintainer_is_the_committer()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitAsAnotherAuthor();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.Repository.RemoteHistory();
        var expected = await scenario.Repository.Authorship(commit);
        var actual = await scenario.Repository.Authorship(history[0]);
        actual.ShouldBe(expected);
        var committer = await scenario.Repository.Committer(history[0]);
        committer.ShouldBe("Test Author <test@example.invalid>");
    }

    [UnixFact]
    public async Task A_signature_that_cannot_be_read_does_not_fail_a_push_that_succeeded()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var first = await scenario.Repository.CommitWorkflow();
        var second = await scenario.Repository.Commit(".github/dependabot.yml", "version: 2\n");
        await scenario.Repository.SignCommitsThatCannotBeRead();

        // Act
        var result = await scenario.AddCommit("--commit", first, "--commit", second, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.Repository.RemoteHistory();
        result.Output.ShouldEndWith(
            $"added {first} as {history[1]}\nadded {second} as {history[0]}\nsignature of {history[1]}: could not be read\nsignature of {history[0]}: could not be read\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Force_adds_the_commit_on_top_of_the_remote_branch_and_leaves_nothing_behind()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        var before = await scenario.Repository.LocalState();
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.Repository.RemoteHistory();
        history[1].ShouldBe(oldTip);
        result.Output.ShouldContain($"added {commit} as {history[0]}\n", StringComparison.Ordinal);
        result.Output.ShouldContain($"signature of {history[0]}: none\n", StringComparison.Ordinal);
        var workflow = await scenario.Repository.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: pull_request");
        var after = await scenario.Repository.LocalState();
        after.ShouldBe(before);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Several_commits_are_added_in_the_given_order_with_one_push()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var first = await scenario.Repository.CommitWorkflow();
        var second = await scenario.Repository.Commit(".github/dependabot.yml", "version: 2\n");
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", first, "--commit", second, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var history = await scenario.Repository.RemoteHistory();
        history[2].ShouldBe(oldTip);
        result.Output.ShouldContain($"added {first} as {history[1]}\n", StringComparison.Ordinal);
        result.Output.ShouldContain($"added {second} as {history[0]}\n", StringComparison.Ordinal);
    }

    [UnixTheory]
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
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.SignCommits(status);

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var tip = await scenario.Repository.RemoteTip();
        result.Output.ShouldContain($"signature of {tip}: {expected}\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_lists_the_files_and_changes_nothing()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("  .github/workflows/ci.yml\n", StringComparison.Ordinal);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        var tip = await scenario.Repository.RemoteTip();
        tip.ShouldBe(oldTip);
        var fetched = await scenario.Repository.HasFetched();
        fetched.ShouldBeFalse();
    }

    [Fact]
    public async Task A_commit_outside_the_allowed_directory_is_refused_unless_allowed()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.Commit("src.txt", "s\n");
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var refused = await scenario.AddCommit("--commit", commit, "--force");
        var tipAfterRefusal = await scenario.Repository.RemoteTip();
        var fetchedAfterRefusal = await scenario.Repository.HasFetched();
        var allowed = await scenario.AddCommit("--commit", commit, "--allow-outside-github", "--force");

        // Assert
        refused.ExitCode.ShouldBe(78, refused.Error);
        refused.Error.ShouldContain("'src.txt'", StringComparison.Ordinal);
        refused.Error.ShouldContain("--allow-outside-github", StringComparison.Ordinal);
        tipAfterRefusal.ShouldBe(oldTip);
        fetchedAfterRefusal.ShouldBeFalse();
        allowed.ExitCode.ShouldBe(0, allowed.Error);
        var added = await scenario.Repository.RemoteFile("src.txt");
        added.ShouldBe("s");
    }

    [Fact]
    public async Task A_conflict_is_refused_with_the_file_names_and_changes_nothing()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        await scenario.Repository.PublishConflictingWorkflow();
        var commit = await scenario.Repository.CommitWorkflow();
        var before = await scenario.Repository.LocalState();
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("conflicts with origin/feature/a in '.github/workflows/ci.yml'", StringComparison.Ordinal);
        var tip = await scenario.Repository.RemoteTip();
        tip.ShouldBe(oldTip);
        var after = await scenario.Repository.LocalState();
        after.ShouldBe(before);
    }

    [Fact]
    public async Task A_commit_whose_changes_the_branch_already_has_is_refused()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.PublishTheChangesOf(commit);
        var oldTip = await scenario.Repository.RemoteTip();
        var before = await scenario.Repository.LocalState();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain($"The branch already has the changes of commit {commit}. Nothing was pushed.", StringComparison.Ordinal);
        var tip = await scenario.Repository.RemoteTip();
        tip.ShouldBe(oldTip);
        var after = await scenario.Repository.LocalState();
        after.ShouldBe(before);
    }

    [UnixFact]
    public async Task A_git_without_the_needed_merge_tree_options_is_named_as_the_reason()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        var oldTip = await scenario.Repository.RemoteTip();

        // Act
        var result = await scenario.AddCommitWithAnOldGit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git 2.43 or later is needed", StringComparison.Ordinal);
        var tip = await scenario.Repository.RemoteTip();
        tip.ShouldBe(oldTip);
    }

    [UnixFact]
    public async Task A_branch_that_was_rewound_after_the_fetch_does_not_get_its_commits_back()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var history = await scenario.Repository.RemoteHistory();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.RewindTheBranchAfterTheFetch();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git push failed", StringComparison.Ordinal);
        var tip = await scenario.Repository.RemoteTip();
        tip.ShouldBe(history[1]);
    }

    [UnixFact]
    public async Task A_branch_that_was_deleted_after_the_fetch_is_not_created_again()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.DeleteTheBranchAfterTheFetch();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git push failed", StringComparison.Ordinal);
        var exists = await scenario.Repository.RemoteHasTheBranch();
        exists.ShouldBeFalse();
    }

    [Fact]
    public async Task Submodule_settings_do_not_change_what_is_fetched_and_pushed()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.ConfigureSubmoduleRecursion();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        var workflow = await scenario.Repository.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: pull_request");
    }

    [UnixFact]
    public async Task A_branch_that_moved_forward_after_the_fetch_keeps_the_other_commit()
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        await scenario.Repository.MoveTheBranchAfterTheFetch();
        var before = await scenario.Repository.LocalState();

        // Act
        var result = await scenario.AddCommit("--commit", commit, "--force");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("git push failed", StringComparison.Ordinal);
        result.Error.ShouldContain("rejected", StringComparison.Ordinal);
        var workflow = await scenario.Repository.RemoteFile(".github/workflows/ci.yml");
        workflow.ShouldBe("on: schedule");
        var after = await scenario.Repository.LocalState();
        after.ShouldBe(before);
    }

    [Theory]
    [InlineData("--branch", "a..b", 78)]
    [InlineData("--remote", "ext::sh", 78)]
    [InlineData("--branch", "missing", 2)]
    [InlineData("--commit", "missing", 2)]
    public async Task An_invalid_or_unknown_name_is_refused_before_the_fetch(string option, string value, int expected)
    {
        // Arrange
        using var scenario = await AddCommitScenario.Create();
        var commit = await scenario.Repository.CommitWorkflow();
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["--branch"] = PublishedBranchRepository.Branch, ["--commit"] = commit, ["--remote"] = "origin", [option] = value };

        // Act
        var result = await scenario.Tool.Run(["add-commit", .. values.SelectMany(static pair => new[] { pair.Key, pair.Value }), "--force"]);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        var fetched = await scenario.Repository.HasFetched();
        fetched.ShouldBeFalse();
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
        var fetched = await scenario.Repository.HasFetched();
        fetched.ShouldBeFalse();
    }
}
