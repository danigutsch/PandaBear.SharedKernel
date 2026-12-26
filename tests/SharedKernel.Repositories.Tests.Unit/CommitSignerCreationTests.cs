using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests signing a branch that the remote does not have yet.</summary>
public sealed class CommitSignerCreationTests
{
    [Fact]
    public async Task A_preview_says_that_the_push_creates_the_branch()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("\nremote commit: none (the branch is created)\n", StringComparison.Ordinal);
        run.Output.ShouldContain("refs/heads/topic, which must not exist yet.", StringComparison.Ordinal);
        var branches = await repository.OriginGit("for-each-ref", "refs/heads/topic");
        branches.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Applying_creates_the_branch_with_only_the_signed_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var mergeBase = await repository.Id("main");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
        var signed = await repository.Id("HEAD");
        var tip = await repository.OriginTip();
        tip.ShouldBe(signed);
        var parent = await repository.Id("HEAD^");
        parent.ShouldBe(mergeBase);
        var tracking = await repository.Id("refs/remotes/origin/topic");
        tracking.ShouldBe(signed);
        await repository.ShouldHaveNoRecoveryReference();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_branch_that_appeared_after_the_preview_is_refused(bool fetched)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var original = await repository.Id("HEAD");
        var review = await repository.ReviewBranch();
        var concurrent = await repository.ConcurrentCommit();
        await repository.MoveOrigin(concurrent);
        if (fetched)
        {
            await repository.Git("fetch", "--quiet");
        }

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The remote branch has changed.");
        await repository.ShouldStillBeAt(original);
        var tip = await repository.OriginTip();
        tip.ShouldBe(concurrent);
    }

    [Fact]
    public async Task A_value_for_a_new_branch_replaces_no_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var original = await repository.Id("HEAD");
        var review = await repository.ReviewBranch();
        await repository.PublishTopicAs("topic");

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_branch_that_appears_between_the_check_and_the_push_keeps_its_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var original = await repository.Id("HEAD");
        var concurrent = await repository.PublishBeforePush();
        await repository.OriginGit("update-ref", "-d", "refs/heads/topic");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        var tip = await repository.OriginTip();
        tip.ShouldBe(concurrent, "The lease accepts no branch at all.");
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_branch_that_appears_at_the_base_is_not_moved_although_that_needs_no_force()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var mergeBase = await repository.PublishBeforePush(await repository.Id("main"));
        await repository.OriginGit("update-ref", "-d", "refs/heads/topic");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        var tip = await repository.OriginTip();
        tip.ShouldBe(mergeBase, "A lease without a commit accepts no existing branch, also not one that the push would only move forward.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_first_branch_of_a_remote_without_a_default_branch_is_refused(bool empty)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var mergeBase = await repository.Id("main");
        await repository.OriginGit("symbolic-ref", "HEAD", "refs/heads/topic");
        if (empty)
        {
            await repository.OriginGit("update-ref", "-d", "refs/heads/main");
        }

        // Act
        var run = await repository.SignBranch(baseRevision: mergeBase);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The remote has no default branch yet, so a first branch would become the default.");
    }

    [Fact]
    public async Task A_branch_is_created_only_under_its_own_name()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        await repository.Git("config", "branch.topic.merge", "refs/heads/release\u202e");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The push would create refs/heads/release\\u202E on the remote, but the local branch is refs/heads/topic.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_creation_that_the_remote_refused_continues_with_the_same_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        var hook = Path.Join(repository.Origin, "hooks", "pre-receive");
        FakeExecutable.WriteScript(hook, "exit 1\n");

        // Act
        var refused = await repository.SignBranch(apply: true);
        var candidate = await repository.Candidate();
        await repository.ReplaceKey();
        var renewed = await repository.SignBranch(apply: true);
        var second = await repository.Candidate();
        File.Delete(hook);
        var applied = await repository.SignBranch(apply: true);

        // Assert
        refused.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        renewed.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        second.ShouldNotBe(candidate);
        applied.ShouldSucceedQuietly();
        var tip = await repository.OriginTip();
        tip.ShouldBe(second);
        await repository.ShouldHaveNoRecoveryReference();
    }

    [Theory]
    [InlineData("topic", "git config branch.topic.remote <remote>", "git config branch.topic.merge refs/heads/topic")]
    [InlineData("topic$(marker)", "git config 'branch.<name>.remote' <remote>", "git config 'branch.<name>.merge' 'refs/heads/<name>'")]
    public async Task A_branch_without_an_upstream_gets_the_commands_that_set_one(string name, string remote, string merge)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("branch", "--unset-upstream");
        await repository.Git("branch", "--quiet", "--move", name);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, remote);
        run.Error.ShouldContain(merge, StringComparison.Ordinal);
        run.Error.ShouldNotContain("$(marker)", StringComparison.Ordinal, "A command to copy holds no text of the repository that a shell could run.");
    }
}
