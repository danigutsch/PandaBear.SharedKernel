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
    public async Task A_commit_as_the_base_gets_a_warning_right_above_the_review_line()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var id = await repository.Id("main");

        // Act
        var run = await repository.SignBranch(baseRevision: id);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain($"\nbase: {id}\n", StringComparison.Ordinal);
        var lines = run.Output.TrimEnd('\n').Split('\n');
        lines[^2].ShouldStartWith($"warning: The base {id} is not checked against the remote", StringComparison.Ordinal);
        lines[^1].ShouldStartWith("review: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_of_another_remote_is_confirmed_by_that_remote_and_shows_its_address()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var address = await repository.AddUpstream();

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");
        var applied = await repository.SignBranch(apply: true, baseRevision: "upstream/main");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain($"\nbase: refs/remotes/upstream/main\nbase address: {address}\n", StringComparison.Ordinal);
        run.Output.ShouldNotContain("warning: ", StringComparison.Ordinal);
        applied.ShouldSucceedQuietly();
    }

    [Theory]
    [InlineData("main", "main")]
    [InlineData("develop", "develop")]
    [InlineData("develop", "main")]
    public async Task A_base_of_another_remote_that_the_push_remote_has_gets_no_warning(string branch, string pushed)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        await repository.AddUpstream();
        await repository.Git("push", "--quiet", "upstream", "HEAD^:refs/heads/" + branch);
        await repository.MoveOrigin(await repository.Id("HEAD^"), pushed);

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/" + branch);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldNotContain("warning: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_of_another_remote_that_the_push_remote_lacks_gets_a_reviewed_warning()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        await repository.AddUpstream();
        await repository.Git("push", "--quiet", "upstream", "HEAD^:refs/heads/main");
        var parent = await repository.Id("HEAD^");
        var head = await repository.Id("HEAD");

        // Act
        var warned = await repository.SignBranch(baseRevision: "upstream/main");
        var warnedReview = await repository.ReviewBranch("upstream/main");
        await repository.MoveOrigin(parent, "main");
        var confirmedReview = await repository.ReviewBranch("upstream/main");
        await repository.MoveOrigin(await repository.Id("main"), "main");
        var refused = await repository.SignBranch(apply: true, baseRevision: "upstream/main", review: confirmedReview);

        // Assert
        warned.ExitCode.ShouldBe(ToolExitCodes.Failed, warned.Error);
        var lines = warned.Output.TrimEnd('\n').Split('\n');
        lines[^2].ShouldBe(
            $"warning: The push remote does not confirm that it has {parent}. The push may publish commits before the base that the push remote does not have, and this preview does not show them.");
        lines[^1].ShouldBe("review: " + warnedReview);
        warnedReview.ShouldNotBe(confirmedReview);
        refused.ShouldNeedAnotherReview();
        await repository.ShouldStillBeAt(head);
    }

    [Fact]
    public async Task A_base_that_the_push_remote_lacks_can_be_applied_with_the_warned_value()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnpublishedTopic();
        await repository.AddUpstream();
        await repository.Git("push", "--quiet", "upstream", "HEAD^:refs/heads/main");

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision: "upstream/main");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("\nwarning: The push remote does not confirm", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tracking_reference_of_another_remote_that_was_moved_forward_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();
        await repository.Git("update-ref", "refs/remotes/upstream/main", "HEAD^");

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision: "upstream/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "refs/remotes/upstream/main has commits that the remote does not have");
        run.Error.ShouldContain("Fetch upstream", StringComparison.Ordinal);
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task Another_address_of_the_base_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();
        var review = await repository.ReviewBranch("upstream/main");
        await repository.Git("remote", "set-url", "upstream", await repository.CopyOrigin("another.git"));

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision: "upstream/main", review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Theory]
    [InlineData("https://operator:secret-marker@example.invalid/owner/name.git", "address of the remote upstream is refused")]
    [InlineData("/srv/secret-marker/name.git", "address of the remote upstream is refused")]
    public async Task An_address_of_the_base_follows_the_rules_of_a_push_address(string address, string expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();
        await repository.Git("remote", "set-url", "upstream", address);

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task An_address_of_the_base_that_git_would_rewrite_again_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();
        await repository.Git("remote", "set-url", "upstream", "first:/name.git");
        await repository.Configure("url.https://example.invalid/.insteadOf", "first:/");
        await repository.Configure("url.https://secret-marker@example.invalid/.insteadOf", "https://example.invalid/");

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "rewrites the address of the remote upstream again");
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other/nested")]
    public async Task A_base_that_does_not_belong_to_exactly_one_remote_is_refused(string? second)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("update-ref", "refs/remotes/other/nested/main", "main");
        if (second is not null)
        {
            await repository.Git("config", "remote.other.url", repository.Address);
            await repository.Git("config", $"remote.{second}.url", repository.Address);
        }

        // Act
        var run = await repository.SignBranch(baseRevision: "other/nested/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "belongs to exactly one configured remote");
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_fork_that_lacks_the_base_is_named_as_the_reason()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "remote.origin.pushurl", await repository.CopyOrigin("fork.git"));
        var first = await repository.Id("HEAD^");
        await repository.MoveOrigin(first, "main");
        await repository.Git("fetch", "--quiet");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The push address is not the address that origin fetches from, such as a fork.");
        run.Error.ShouldContain("refs/remotes/origin/main has commits that the push address does not have in refs/heads/main", StringComparison.Ordinal);
        run.Error.ShouldNotContain("Fetch origin", StringComparison.Ordinal);
    }
}
