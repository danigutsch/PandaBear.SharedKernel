using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests how a branch publication that stopped halfway continues.</summary>
public sealed class CommitSignerRecoveryTests
{
    [Fact]
    public async Task A_refused_push_keeps_the_signed_commit_for_the_next_run()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");
        await repository.RefuseRewrites();

        // Act
        var refused = await repository.SignBranch(apply: true);
        var candidate = await repository.Candidate();
        var tip = await repository.OriginTip();
        var head = await repository.Id("HEAD");
        await repository.AcceptRewrites();
        var retried = await repository.SignBranch(apply: true);

        // Assert
        refused.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        tip.ShouldBe(original);
        head.ShouldBe(original);
        await repository.Git("verify-commit", candidate);
        retried.ShouldSucceedQuietly();
        var published = await repository.OriginTip();
        published.ShouldBe(candidate, "The next run publishes the commit that was already signed.");
    }

    [Fact]
    public async Task A_push_whose_acknowledgement_was_lost_is_adopted()
    {
        // Arrange
        var (repository, candidate) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        await repository.MoveOrigin(candidate);
        await repository.Git("fetch", "--quiet");

        // Act
        var preview = await repository.SignBranch();
        var applied = await repository.SignBranch(apply: true);

        // Assert
        preview.ExitCode.ShouldBe(ToolExitCodes.Failed, preview.Error);
        applied.ShouldSucceedQuietly();
        var head = await repository.Id("HEAD");
        head.ShouldBe(candidate);
        await repository.ShouldHaveNoRecoveryReference();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_replaced_signing_key_signs_again_and_keeps_the_lease(bool acknowledged)
    {
        // Arrange
        var (repository, candidate) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        var original = await repository.Id("HEAD");
        if (acknowledged)
        {
            await repository.MoveOrigin(candidate);
            await repository.Git("fetch", "--quiet");
        }

        var remoteTip = await repository.OriginTip();
        await repository.ReplaceKey();

        // Act
        var refused = await repository.SignBranch(apply: true);
        var renewed = await repository.Candidate();
        await repository.MoveOrigin(await repository.ConcurrentCommit());
        var diverged = await repository.SignBranch(apply: true);
        await repository.MoveOrigin(remoteTip);
        await repository.AcceptRewrites();
        var applied = await repository.SignBranch(apply: true);

        // Assert
        refused.ShouldFail(ToolExitCodes.NoResult, "Git push failed");
        renewed.ShouldNotBe(candidate, "The commit is signed again with the new key.");
        diverged.ShouldFail(ToolExitCodes.NoResult, "The remote branch has changed.");
        applied.ShouldSucceedQuietly();
        var tip = await repository.OriginTip();
        tip.ShouldBe(renewed);
        var head = await repository.Id("HEAD");
        head.ShouldBe(renewed);
        var fingerprint = await repository.Git("log", "-1", "--format=%GF");
        var expected = await repository.Fingerprint();
        expected.ShouldContain(fingerprint, StringComparison.Ordinal);
        var tree = await repository.Id("HEAD^{tree}");
        var originalTree = await repository.Id(original + "^{tree}");
        tree.ShouldBe(originalTree);
        await repository.ShouldHaveNoRecoveryReference();
        var again = await repository.SignBranch();
        again.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_preview_after_a_replaced_key_keeps_the_saved_commit()
    {
        // Arrange
        var (repository, candidate) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        await repository.ReplaceKey();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        var saved = await repository.Candidate();
        saved.ShouldBe(candidate);
    }

    [Fact]
    public async Task A_saved_commit_that_was_replaced_is_refused()
    {
        // Arrange
        var (repository, _) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        var name = await repository.Git("for-each-ref", "--format=%(refname)", SigningRepository.CandidateRefs);
        await repository.Git("update-ref", name, await repository.ConcurrentCommit());
        await repository.AcceptRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "saved signed commit does not match");
        var tip = await repository.OriginTip();
        var head = await repository.Id("HEAD");
        tip.ShouldBe(head);
    }

    [Theory]
    [InlineData("feat: another message", null, null, null)]
    [InlineData(null, "Another Author", null, null)]
    [InlineData(null, null, "another@example.invalid", null)]
    [InlineData(null, null, null, "2001-02-03T04:05:06Z")]
    public async Task A_planted_commit_of_the_same_key_with_other_content_is_refused(string? message, string? name, string? email, string? date)
    {
        // Arrange
        var (repository, _) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        var original = await repository.Id("HEAD");
        await repository.PlantCandidate(message, name, email, date);
        await repository.AcceptRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "saved signed commit does not match");
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
    }

    [Fact]
    public async Task A_saved_commit_with_the_reviewed_content_is_published()
    {
        // Arrange
        var (repository, _) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        var saved = await repository.PlantCandidate();
        await repository.AcceptRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var tip = await repository.OriginTip();
        tip.ShouldBe(saved);
    }

    [Fact]
    public async Task A_saved_commit_of_another_committer_is_signed_again()
    {
        // Arrange
        var (repository, candidate) = await SigningRepository.WithRefusedPublication();
        using var disposal = repository;
        await repository.Configure("user.name", "Renamed Operator");
        await repository.AcceptRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("\ncommitter: Renamed Operator <operator@example.invalid>\n", StringComparison.Ordinal);
        var tip = await repository.OriginTip();
        tip.ShouldNotBe(candidate);
        var committer = await repository.Git("log", "-1", "--format=%cn", tip);
        committer.ShouldBe("Renamed Operator", "The commit carries the committer that the run printed.");
    }
}
