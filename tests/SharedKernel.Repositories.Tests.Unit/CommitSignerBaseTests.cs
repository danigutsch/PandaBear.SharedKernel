using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that the base of a branch hides no commit that the push would publish.</summary>
public sealed class CommitSignerBaseTests
{
    [Fact]
    public async Task A_tracking_reference_that_was_moved_forward_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("update-ref", "refs/remotes/origin/main", "HEAD^");

        // Act
        var preview = await repository.SignBranch();
        var applied = await repository.SignBranch(apply: true);

        // Assert
        preview.ShouldFail(ToolExitCodes.NoResult, "refs/remotes/origin/main has commits that the remote does not have");
        applied.ShouldFail(ToolExitCodes.NoResult, "refs/remotes/origin/main has commits that the remote does not have");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_tracking_reference_that_the_remote_confirms_is_shown_by_its_name()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("\nbase: refs/remotes/origin/main\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_remote_base_with_newer_commits_that_the_checkout_has_is_accepted()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var newer = await repository.Git("commit-tree", "main^{tree}", "-p", "main", "-m", "newer");
        await repository.MoveOrigin(newer, "main");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_remote_base_with_a_commit_that_was_not_fetched_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.MoveOrigin(await repository.Id("main"), "main");
        var newer = await repository.OriginGit(
            "-c", "user.name=Other", "-c", "user.email=other@example.invalid", "commit-tree", "main^{tree}", "-p", "main", "-m", "newer");
        await repository.OriginGit("update-ref", "refs/heads/main", newer);

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Fetch origin");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_tracking_reference_without_a_branch_on_the_remote_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("update-ref", "refs/remotes/origin/planted", "HEAD^");

        // Act
        var run = await repository.SignBranch(baseRevision: "origin/planted");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The remote has no branch refs/heads/planted");
    }

    [Fact]
    public async Task A_base_that_the_remote_cannot_confirm_is_marked_for_the_review()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var id = await repository.Id("main");
        await repository.Git("update-ref", "refs/remotes/other/main", id);

        // Act
        var raw = await repository.SignBranch(baseRevision: id);
        var other = await repository.SignBranch(baseRevision: "other/main");

        // Assert
        raw.ExitCode.ShouldBe(ToolExitCodes.Failed, raw.Error);
        raw.Output.ShouldContain($"\nbase: {id} (not checked against the remote)\n", StringComparison.Ordinal);
        other.ExitCode.ShouldBe(ToolExitCodes.Failed, other.Error);
        other.Output.ShouldContain($"\nbase: {id} (not checked against the remote)\n", StringComparison.Ordinal);
    }
}
