using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that a run signs and publishes only what the preview showed.</summary>
public sealed class CommitSignerReviewTests
{
    [Fact]
    public async Task A_head_preview_names_everything_that_the_signature_covers()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var head = await repository.Id("HEAD");
        var tree = await repository.Id("HEAD^{tree}");
        var fingerprint = await repository.Fingerprint();

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(
            $"\ncommit: {head}\ntree: {tree}\nparent: {head}\ncommitter: Operator <operator@example.invalid>\nkey: {fingerprint.Split(' ')[1]}\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_preview_names_everything_that_the_signature_covers_and_the_destination()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var head = await repository.Id("HEAD");
        var tree = await repository.Id("HEAD^{tree}");
        var parent = await repository.Id("main");
        var fingerprint = await repository.Fingerprint();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(
            $"\ncommit: {head}\ntree: {tree}\nparent: {parent}\npush address: {repository.Address}\ncommitter: Operator <operator@example.invalid>\nkey: {fingerprint.Split(' ')[1]}\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_with_another_commit_than_the_preview_is_not_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        var review = await repository.ReviewBranch();
        await repository.AddCommit("fix: added after the review");
        var changed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldStillBeAt(changed);
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [Fact]
    public async Task A_head_that_changed_after_its_preview_is_not_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var review = await repository.ReviewHead();
        await repository.AddCommit("fix: added after the review");
        var changed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldStillBeAt(changed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("HEAD")]
    [InlineData("0123456789abcdef")]
    public async Task Applying_needs_a_complete_review_value(string? review)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();

        // Act
        var head = await repository.SignHead(apply: true, review: review);
        var branch = await repository.SignBranch(apply: true, review: review);

        // Assert
        head.ShouldFail(ToolExitCodes.NoResult, "64 hexadecimal digits");
        branch.ShouldFail(ToolExitCodes.NoResult, "64 hexadecimal digits");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task The_beginning_of_the_right_value_is_not_enough()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var review = await repository.ReviewBranch();

        // Act
        var run = await repository.SignBranch(apply: true, review: review[..12]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "64 hexadecimal digits");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_review_value_in_mixed_case_is_accepted()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var head = await repository.ReviewHead();
        var mixed = string.Concat(head.Select(static (digit, index) => index % 2 == 0 ? char.ToUpperInvariant(digit) : digit));

        // Act
        var run = await repository.SignHead(apply: true, review: mixed);

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_value_for_the_other_command_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var head = await repository.ReviewHead();
        var branch = await repository.ReviewBranch();

        // Act
        var signedHead = await repository.SignHead(apply: true, review: branch);
        var signedBranch = await repository.SignBranch(apply: true, review: head);

        // Assert
        signedHead.ShouldNeedAnotherReview();
        signedBranch.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task Another_push_target_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.PublishTopicAs("release");
        var review = await repository.ReviewBranch();
        await repository.Git("config", "branch.topic.merge", "refs/heads/release");

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
        var release = await repository.OriginTip("release");
        var head = await repository.Id("HEAD");
        release.ShouldBe(head);
    }

    [Fact]
    public async Task Another_push_address_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var review = await repository.ReviewBranch();
        await repository.Git("config", "remote.origin.pushurl", await repository.CopyOrigin("other.git"));

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
        var other = await repository.Git("--git-dir", repository.At("other.git"), "rev-parse", "refs/heads/topic");
        var head = await repository.Id("HEAD");
        other.ShouldBe(head);
    }

    [Theory]
    [InlineData("user.email")]
    [InlineData("committer.email")]
    [InlineData("committer.name")]
    public async Task Another_committer_than_the_reviewed_one_is_refused(string setting)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var headReview = await repository.ReviewHead();
        var branchReview = await repository.ReviewBranch();
        await repository.Git("config", setting, "agent@example.invalid");

        // Act
        var head = await repository.SignHead(apply: true, review: headReview);
        var branch = await repository.SignBranch(apply: true, review: branchReview);

        // Assert
        head.ShouldNeedAnotherReview();
        branch.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task Another_base_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var review = await repository.ReviewBranch();
        var first = await repository.Id("HEAD^");
        await repository.MoveOrigin(first, "main");
        await repository.Git("update-ref", "refs/remotes/origin/main", first);

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task Another_remote_commit_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var review = await repository.ReviewBranch();
        var original = await repository.Id("HEAD");
        var earlier = await repository.Id("HEAD^");
        await repository.MoveOrigin(earlier);
        await repository.Git("update-ref", "refs/remotes/origin/topic", earlier);

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldStillBeAt(original);
        var tip = await repository.OriginTip();
        tip.ShouldBe(earlier);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_old_review_value_writes_and_publishes_nothing_when_nothing_is_left_to_sign()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var branchReview = await repository.ReviewBranch();
        var headReview = await repository.ReviewHead();
        var applied = await repository.SignBranch(apply: true, review: branchReview);
        applied.ShouldSucceed();
        var references = await repository.Git("for-each-ref");
        var remoteReferences = await repository.OriginGit("for-each-ref");
        var recording = repository.RecordGit();

        // Act
        var branch = await repository.SignBranch(apply: true, review: branchReview);
        var head = await repository.SignHead(apply: true, review: headReview);

        // Assert
        branch.ShouldSucceedQuietly();
        branch.Output.ShouldStartWith($"push address: {repository.Address}\nNothing to sign: ", StringComparison.Ordinal);
        head.ShouldSucceedQuietly();
        head.Output.ShouldStartWith("Nothing to sign: ", StringComparison.Ordinal);
        recording.Calls().ShouldNotContain(static call =>
            call.Contains(" push ", StringComparison.Ordinal) || call.Contains(" update-ref ", StringComparison.Ordinal) || call.Contains(" commit-tree ", StringComparison.Ordinal));
        var current = await repository.Git("for-each-ref");
        current.ShouldBe(references);
        var currentRemote = await repository.OriginGit("for-each-ref");
        currentRemote.ShouldBe(remoteReferences);
    }

    [Fact]
    public async Task Another_key_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var headReview = await repository.ReviewHead();
        var branchReview = await repository.ReviewBranch();
        await repository.ReplaceKey();

        // Act
        var head = await repository.SignHead(apply: true, review: headReview);
        var branch = await repository.SignBranch(apply: true, review: branchReview);

        // Assert
        head.ShouldNeedAnotherReview();
        branch.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_replacement_object_does_not_hide_the_reviewed_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var replacement = await repository.Git("commit-tree", "HEAD^{tree}", "-p", "HEAD^", "-m", "docs: harmless");
        await repository.Git("replace", "HEAD", replacement);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.Output.ShouldContain("fix: second topic change", StringComparison.Ordinal);
        run.Output.ShouldNotContain("docs: harmless", StringComparison.Ordinal);
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false, "url.*.insteadof")]
    [InlineData(true, "rewrites the push address")]
    public async Task A_rewrite_of_the_address_that_appears_after_the_first_check_stops_the_push(bool global, string expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        repository.ConfigureDuringSignature(
            global ? repository.OperatorConfiguration : Path.Join(repository.Checkout, ".git", "config"),
            "[url \"ssh://git@other.example.invalid/\"]\n\tinsteadOf = ssh://git@example.invalid/\n");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [Fact]
    public async Task Commits_that_a_grafts_file_hides_are_shown()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await File.WriteAllTextAsync(
            Path.Join(repository.Checkout, ".git", "info", "grafts"),
            await repository.Id("HEAD") + " " + await repository.Id("main") + "\n", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.Output.ShouldContain("feat: first topic change", StringComparison.Ordinal);
    }
}
