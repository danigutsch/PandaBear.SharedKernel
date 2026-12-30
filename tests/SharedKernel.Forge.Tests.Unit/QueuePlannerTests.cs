namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards what one round of the merge train decides.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class QueuePlannerTests
{
    [Fact]
    public void A_green_level_pull_request_lands_alone_although_more_are_ready()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(2), Rows.Row(1)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Merge.ShouldHaveSingleItem().Number.ShouldBe(1, "one merge moves the trunk under every other pull request, so the lowest lands and the queue is read again");
        step.Sync.ShouldBeNull();
        step.Batch.ShouldBeEmpty();
    }

    [Fact]
    public void A_fix_lands_before_an_older_feature()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1), Rows.Row(2, title: "fix(ci): repair")], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Merge.ShouldHaveSingleItem().Number.ShouldBe(2);
    }

    [Fact]
    public void A_fix_that_cannot_land_does_not_hold_a_feature_that_can()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1), Rows.Row(2, mergeable: false, title: "fix: broken")], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Merge.ShouldHaveSingleItem().Number.ShouldBe(1, "readiness is decided before urgency");
    }

    [Fact]
    public void A_red_level_head_is_parked_as_red()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Failure)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Park.ShouldHaveSingleItem().Why.ShouldBe(QueuePlanner.ParkRed);
    }

    [Fact]
    public void A_red_behind_head_is_re_synced_and_not_parked()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Failure, behind: 2)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Park.ShouldBeEmpty();
        step.Sync.ShouldNotBeNull().Number.ShouldBe(1, "a failure on a behind head is no verdict about the branch yet");
    }

    [Fact]
    public void A_conflict_is_parked_as_a_conflict_even_while_it_is_red()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Failure, mergeable: false)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Park.ShouldHaveSingleItem().Why.ShouldBe(QueuePlanner.ParkConflict);
    }

    [Fact]
    public void A_stacked_child_is_neither_merged_nor_re_synced_nor_parked()
    {
        // Arrange
        var parent = Rows.Row(1, CheckState.Pending);
        var child = Rows.Row(2, CheckState.Failure, behind: 1, @base: parent.Head);

        // Act
        var step = QueuePlanner.Plan([parent, child], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Merge.ShouldBeEmpty();
        step.Park.ShouldBeEmpty();
        step.Sync.ShouldBeNull();
    }

    [Fact]
    public void A_parked_parent_still_holds_its_child()
    {
        // Arrange
        var parent = Rows.Row(1) with { Parked = true };
        var child = Rows.Row(2, @base: parent.Head);

        // Act
        var step = QueuePlanner.Plan([parent, child], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Merge.ShouldBeEmpty("a child that merged would land in the branch of its parent and not in the trunk");
    }

    [Fact]
    public void A_pending_round_on_a_behind_head_is_not_waited_for()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Pending, behind: 1)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Sync.ShouldNotBeNull().Number.ShouldBe(1);
    }

    [Fact]
    public void A_pending_round_on_a_level_head_is_waited_for()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Pending)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.ShouldBe(QueueStep.Idle with { Park = step.Park }, "the round that decides the pull request is never touched");
        step.Park.ShouldBeEmpty();
    }

    [Fact]
    public void A_cancelled_round_is_waited_out()
    {
        // Act
        var step = QueuePlanner.Plan([Rows.Row(1, CheckState.Cancelled)], Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Park.ShouldBeEmpty();
        step.Sync.ShouldBeNull();
    }

    [Fact]
    public void A_contradicted_failure_is_re_synced_once_and_then_parked()
    {
        // Arrange
        var row = Rows.Row(1, CheckState.Contradicted);

        // Act
        var first = QueuePlanner.Plan([row], Rows.Policy, QueueMemory.Empty);
        var second = QueuePlanner.Plan([row], Rows.Policy, QueueMemory.Empty with { Resynced = new HashSet<long> { 1 } });

        // Assert
        first.Sync.ShouldNotBeNull().Number.ShouldBe(1);
        second.Park.ShouldHaveSingleItem().Why.ShouldBe(QueuePlanner.ParkStuck);
        second.Sync.ShouldBeNull();
    }

    [Fact]
    public void Four_green_behind_pull_requests_become_a_batch_at_once()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(1, behind: 1), Rows.Row(2, behind: 1), Rows.Row(3, behind: 1), Rows.Row(4, behind: 1), Rows.Row(5, behind: 1)];

        // Act
        var step = QueuePlanner.Plan(rows, Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Batch.Select(static row => row.Number).ShouldBe([1L, 2L, 3L, 4L]);
        step.Sync.ShouldBeNull();
    }

    [Fact]
    public void Two_green_behind_pull_requests_wait_for_more_and_one_is_re_synced_meanwhile()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(1, behind: 3), Rows.Row(2, behind: 1)];

        // Act
        var step = QueuePlanner.Plan(rows, Rows.Policy, QueueMemory.Empty);

        // Assert
        step.Batch.ShouldBeEmpty();
        step.Sync.ShouldNotBeNull().Number.ShouldBe(2, "the branch that is least behind has the best chance of surviving the round");
    }

    [Fact]
    public void Two_green_behind_pull_requests_become_a_batch_once_the_queue_has_stood_still()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(1, behind: 1), Rows.Row(2, behind: 1)];

        // Act
        var step = QueuePlanner.Plan(rows, Rows.Policy, QueueMemory.Empty with { Waited = true });

        // Assert
        step.Batch.ShouldHaveCount(2);
    }

    [Fact]
    public void A_batch_holds_no_culprit_no_stacked_pull_request_and_only_the_suspects()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(1, behind: 1), Rows.Row(2, behind: 1), Rows.Row(3, behind: 1), Rows.Row(4, behind: 1), Rows.Row(5, behind: 1, @base: "release")];
        var memory = new QueueMemory(new HashSet<long>(), new HashSet<long> { 1, 2, 3, 5 }, new HashSet<long> { 3 }, Waited: false);

        // Act
        var step = QueuePlanner.Plan(rows, Rows.Policy, memory);

        // Assert
        step.Batch.Select(static row => row.Number).ShouldBe([1L, 2L], "a narrowed batch does not wait, leaves the culprit to its own round, and takes only pull requests onto the trunk");
    }

    [Fact]
    public void With_a_batch_size_of_one_behind_pull_requests_are_re_synced_and_never_batched()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(1, behind: 3), Rows.Row(2, behind: 1)];
        var policy = Rows.Policy with { BatchSize = 1 };

        // Act
        var step = QueuePlanner.Plan(rows, policy, QueueMemory.Empty with { Waited = true });

        // Assert
        step.Batch.ShouldBeEmpty("a candidate is a new pull request, and it has none of the approvals of its members");
        step.Sync.ShouldNotBeNull().Number.ShouldBe(2);
    }

    [Fact]
    public void Without_the_up_to_date_rule_a_behind_pull_request_lands_and_nothing_is_rebased()
    {
        // Arrange
        var policy = Rows.Policy with { RequireUpToDate = false };

        // Act
        var landing = QueuePlanner.Plan([Rows.Row(1, behind: 4)], policy, QueueMemory.Empty);
        var waiting = QueuePlanner.Plan([Rows.Row(1, CheckState.Pending, behind: 4)], policy, QueueMemory.Empty);

        // Assert
        landing.Merge.ShouldHaveSingleItem().Number.ShouldBe(1);
        waiting.Sync.ShouldBeNull();
        waiting.Batch.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(new long[] { 1, 2, 3, 4 }, new long[] { 1, 2 }, new long[] { 3, 4 })]
    [InlineData(new long[] { 1, 2, 3 }, new long[] { 1 }, new long[] { 2, 3 })]
    [InlineData(new long[] { 1 }, new long[] { 1 }, new long[0])]
    public void A_red_batch_is_halved(long[] members, long[] suspects, long[] waiting)
    {
        // Act
        var halves = QueuePlanner.Narrow(members);

        // Assert
        halves.Suspects.ShouldBe(suspects);
        halves.Waiting.ShouldBe(waiting);
    }
}
