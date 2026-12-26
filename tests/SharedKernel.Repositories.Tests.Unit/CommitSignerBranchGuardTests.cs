using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests which branches cannot be replaced and what stops a run before it changes anything.</summary>
public sealed class CommitSignerBranchGuardTests
{
    [Fact]
    public async Task The_main_branch_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("switch", "--quiet", "main");
        await repository.AddCommit("fix: local change on main");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "main or base branch");
    }

    [Fact]
    public async Task A_branch_that_publishes_to_main_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "branch.topic.merge", "refs/heads/main");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "main or base branch");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task The_default_branch_of_the_remote_is_refused_whatever_its_name()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.OriginGit("symbolic-ref", "HEAD", "refs/heads/topic");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "default branch of the remote");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_base_that_is_the_published_branch_itself_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddCommit("fix: not published yet");

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision: "origin/topic");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "main or base branch");
    }

    [Theory]
    [InlineData("HEAD", "remote-tracking branch")]
    [InlineData("topic", "remote-tracking branch")]
    [InlineData("main", "remote-tracking branch")]
    [InlineData("refs/heads/main", "remote-tracking branch")]
    [InlineData("origin/main^{commit}", "remote-tracking branch")]
    [InlineData("missing", "Git rev-parse failed")]
    [InlineData("", "base revision")]
    [InlineData("--all", "base revision")]
    [InlineData("origin/main\nHEAD", "base revision")]
    public async Task A_base_that_cannot_be_one_is_refused(string baseRevision, string expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
        await repository.ShouldHaveUnchangedTopic();
    }

    [Theory]
    [InlineData("branch")]
    [InlineData("tag")]
    public async Task A_base_name_that_a_local_reference_shadows_is_refused(string kind)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git(kind, "origin/main", "HEAD^");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "remote-tracking branch");
        run.Output.ShouldBe(string.Empty, "Nothing is proposed for another base.");
    }

    [Fact]
    public async Task A_base_that_is_a_full_commit_ID_is_used()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var mergeBase = await repository.Id("main");

        // Act
        var run = await repository.SignBranch(baseRevision: mergeBase);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain($"\nparent: {mergeBase}\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_that_contains_the_branch_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();

        // Act
        var run = await repository.SignBranch(apply: true, baseRevision: await repository.Id("HEAD"));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "no commits beyond its base");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_shortened_commit_ID_is_no_base()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var mergeBase = await repository.Id("main");

        // Act
        var run = await repository.SignBranch(baseRevision: mergeBase[..12]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "remote-tracking branch");
    }

    [Fact]
    public async Task A_branch_without_an_upstream_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("branch", "--unset-upstream");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "remote-tracking upstream");
    }

    [Fact]
    public async Task Unstaged_changes_are_no_obstacle_and_survive()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.WriteTracked("unstaged");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var text = await File.ReadAllTextAsync(repository.TrackedFile, TestContext.Current.CancellationToken);
        text.ShouldBe("unstaged");
        var committed = await repository.Git("show", "HEAD:tracked");
        committed.ShouldBe("topic", "The signed commit has the reviewed content.");
        var staged = await repository.Git("diff", "--cached", "--name-only");
        staged.ShouldBe(string.Empty, "The index still matches the branch.");
    }

    [Fact]
    public async Task Staged_changes_are_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.WriteTracked("staged");
        await repository.Git("add", "tracked");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "staged changes");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task Untracked_files_are_no_obstacle()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await File.WriteAllTextAsync(Path.Join(repository.Checkout, "untracked"), "text", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_key_that_is_not_in_an_agent_changes_nothing_and_explains_itself()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Configure("user.signingkey", "key::" + await SigningRepository.PublicKey(repository.Key));

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "could not sign");
        run.Error.ShouldContain("\n  | error: ", StringComparison.Ordinal);
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_key_that_cannot_sign_changes_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "--global", "user.signingkey", repository.Key + ".absent");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "could not sign");
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task A_signature_that_the_repository_does_not_trust_is_not_published()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.TrustNobody();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "trust check");
        run.Error.ShouldContain("\n  | ", StringComparison.Ordinal, "The answer of Git explains the refusal.");
        await repository.ShouldHaveUnchangedTopic();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_checkout_that_switches_while_the_key_signs_publishes_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        await repository.SwitchDuringSignature();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "switched away from refs/heads/topic");
        var topic = await repository.Id("topic");
        topic.ShouldBe(original);
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_remote_branch_that_someone_else_moved_is_refused(bool fetched)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        var concurrent = await repository.ConcurrentCommit();
        await repository.MoveOrigin(concurrent);
        if (fetched)
        {
            await repository.Git("fetch", "--quiet");
        }

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The remote branch has changed.");
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
        var tip = await repository.OriginTip();
        tip.ShouldBe(concurrent, "The commit of the other writer stays.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_remote_branch_that_moves_between_the_check_and_the_push_keeps_its_commit()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        var concurrent = await repository.PublishBeforePush();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        var tip = await repository.OriginTip();
        tip.ShouldBe(concurrent, "The lease protects the commit of the other writer.");
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
    }

    [Fact]
    public async Task A_remote_branch_that_was_deleted_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.OriginGit("update-ref", "-d", "refs/heads/topic");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "no longer exists");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("https://operator:secret-marker@example.invalid/owner/name.git")]
    [InlineData("https://secret-marker@example.invalid/owner/name.git")]
    [InlineData("https://example.invalid/owner/name.git?token=secret-marker")]
    public async Task An_address_with_credentials_is_refused_before_git_receives_it(string address)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("remote", "set-url", "--push", "origin", address);
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "push address");
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        run.Output.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        var calls = recording.Calls();
        calls.ShouldNotContain(static call => call.Contains("secret-marker", StringComparison.Ordinal) || call.Contains("ls-remote", StringComparison.Ordinal));
        await repository.ShouldHaveUnchangedTopic();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_address_that_git_would_rewrite_again_is_refused_before_a_connection()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("remote", "set-url", "origin", "first:/name.git");
        await repository.Git("config", "--global", "url.https://example.invalid/.pushInsteadOf", "first:/");
        await repository.Git("config", "--global", "url.https://secret-marker@example.invalid/.insteadOf", "https://example.invalid/");
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "rewrites the push address");
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        var calls = recording.Calls();
        calls.ShouldNotContain(static call => call.Contains("ls-remote --symref", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_remote_with_two_push_addresses_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("remote", "set-url", "--add", "--push", "origin", repository.Origin);
        await repository.Git("remote", "set-url", "--add", "--push", "origin", repository.At("second.git"));

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "exactly one push address of the upstream");
    }
}
