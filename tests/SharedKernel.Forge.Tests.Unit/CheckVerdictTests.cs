namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how the statuses of a commit become one verdict.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class CheckVerdictTests
{
    private const string Run = "https://forge.example/owner/name/actions/runs/1333/jobs/0";

    [Fact]
    public void Only_the_required_checks_count()
    {
        // Arrange
        CommitCheck[] checks = [new("check / test (pull_request)", "success", null), new("optional / lint", "failure", null)];

        // Act
        var state = CheckVerdict.Combine(checks, ["check / *"]);

        // Assert
        state.ShouldBe(CheckState.Success);
    }

    [Fact]
    public void A_required_check_that_has_not_reported_is_pending()
    {
        // Arrange
        CommitCheck[] checks = [new("check / test (pull_request)", "success", null)];

        // Act
        var state = CheckVerdict.Combine(checks, ["check / *", "pr-policy / *"]);

        // Assert
        state.ShouldBe(CheckState.Pending, "the combined status of the forge is green here, and the merge would be refused");
    }

    [Theory]
    [InlineData("failure")]
    [InlineData("error")]
    public void A_failed_check_wins_over_a_pending_one(string failed)
    {
        // Arrange
        CommitCheck[] checks = [new("a", "pending", null), new("b", failed, null)];

        // Act
        var state = CheckVerdict.Combine(checks, []);

        // Assert
        state.ShouldBe(CheckState.Failure);
    }

    [Fact]
    public void A_commit_without_checks_has_no_verdict()
    {
        // Act
        var state = CheckVerdict.Combine([], []);

        // Assert
        state.ShouldBe(CheckState.None, "nothing stands behind a merge of a commit that no check judged");
    }

    [Fact]
    public void A_failure_whose_run_finished_all_green_is_contradicted()
    {
        // Arrange
        CommitCheck[] checks = [new("check", "failure", Run)];
        ActionTask[] tasks = [new(1333, "sha", "success"), new(1333, "sha", "success"), new(1389, "other", "failure")];

        // Act
        var state = CheckVerdict.JudgeFailure(checks, [], "sha", tasks);

        // Assert
        state.ShouldBe(CheckState.Contradicted);
    }

    [Fact]
    public void A_failure_whose_run_is_still_going_is_cancelled()
    {
        // Arrange
        CommitCheck[] checks = [new("check", "failure", Run)];
        ActionTask[] tasks = [new(1333, "sha", "success"), new(1333, "sha", "running")];

        // Act
        var state = CheckVerdict.JudgeFailure(checks, [], "sha", tasks);

        // Assert
        state.ShouldBe(CheckState.Cancelled);
    }

    [Fact]
    public void A_failure_whose_run_has_a_failed_job_is_a_failure()
    {
        // Arrange
        CommitCheck[] checks = [new("check", "failure", Run)];
        ActionTask[] tasks = [new(1333, "sha", "success"), new(1333, "sha", "failure")];

        // Act
        var state = CheckVerdict.JudgeFailure(checks, [], "sha", tasks);

        // Assert
        state.ShouldBe(CheckState.Failure);
    }

    [Fact]
    public void A_failure_whose_run_cannot_be_read_is_cancelled_only_when_every_job_of_the_commit_was()
    {
        // Arrange
        CommitCheck[] checks = [new("check", "failure", null)];

        // Act
        var cancelled = CheckVerdict.JudgeFailure(checks, [], "sha", [new(7, "sha", "cancelled")]);
        var failed = CheckVerdict.JudgeFailure(checks, [], "sha", [new(7, "sha", "cancelled"), new(8, "sha", "failure")]);
        var unknown = CheckVerdict.JudgeFailure(checks, [], "sha", []);

        // Assert
        cancelled.ShouldBe(CheckState.Cancelled);
        failed.ShouldBe(CheckState.Failure);
        unknown.ShouldBe(CheckState.Failure, "a failure that nothing explains is never merged on");
    }
}
