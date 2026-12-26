namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards what the train does when the forge or Git does not do what was asked.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TrainFailureTests
{
    [Fact]
    public async Task A_call_without_an_answer_is_tried_again_next_round()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        var failed = false;
        scenario.Forge.Fault = call => call == "list" && !failed && (failed = true) ? new ForgeException("no answer") : null;

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeTrue();
        scenario.Lines.ShouldContain("forge hiccup reading the queue: no answer");
        scenario.Lines.ShouldContain("queue clear (parked: [], forge hiccups retried: 1)");
    }

    [Fact]
    public async Task An_answer_about_the_request_ends_the_run()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Fault = static call => call == "list" ? new ForgeException("the token is not accepted", 401) : null;

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeFalse();
        scenario.Lines[0].ShouldBe("GAVE UP reading the queue, the forge answered about the request: the token is not accepted", "asking again would hide the reason");
        scenario.Forge.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_watching_train_keeps_reading_an_empty_queue_until_its_time_is_up()
    {
        // Arrange
        var scenario = new TrainScenario();

        // Act
        var result = await scenario.WatchTrain(TestContext.Current.CancellationToken);

        // Assert
        result.QueueEmptied.ShouldBeFalse();
        scenario.Lines.Count(static line => line.StartsWith("queue clear", StringComparison.Ordinal)).ShouldBe(10);
    }

    [Fact]
    public async Task A_merge_that_the_forge_refuses_parks_the_pull_request_with_the_reason()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Fault = static call => call == "merge #1" ? new ForgeException("the head moved", 409) : null;

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Parked[1].ShouldBe("the forge refused the merge: the head moved");
        scenario.Lines.ShouldContain("#1 merge call: the head moved");
    }

    [Fact]
    public async Task A_merge_that_cannot_be_read_back_is_not_sent_again()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Fault = static call => call == "read #1" ? new ForgeException("timeout") : null;

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.CallsOf("merge").ShouldHaveSingleItem();
        scenario.Lines.ShouldContain("forge hiccup reading #1 back: timeout");
    }

    [Fact]
    public async Task A_head_branch_that_the_forge_keeps_after_the_merge_fails_the_run()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.KeepsBranches = true;

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Stranded.Keys.ShouldBe([1L]);
        result.Succeeded.ShouldBeFalse("a pull request stacked on that branch keeps a base that no longer leads to the trunk");
    }

    [Fact]
    public async Task A_parked_pull_request_is_judged_again_when_its_head_moves()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, mergeable: false);
        var reads = 0;
        scenario.Forge.Fault = call =>
        {
            if (call == "list" && ++reads == 2)
            {
                scenario.Forge.Rehead(1, "moved");
            }

            return null;
        };

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Parked.Keys.ShouldBe([1L]);
        scenario.Lines.Count(static line => line.Contains(QueuePlanner.ParkConflict, StringComparison.Ordinal)).ShouldBe(2, "a park is about the head it was measured on");
    }

    [Fact]
    public async Task A_candidate_left_behind_by_an_earlier_train_is_closed_and_never_judged()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(7, head: "train/candidate-1-2");

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeTrue();
        scenario.Forge.Calls.ShouldBe(["close #7", "delete train/candidate-1-2"], "landing it would land members that nobody tracks");
        scenario.Lines[0].ShouldBe("candidate #7 train/candidate-1-2: left behind by an earlier train, closing");
    }

    [Fact]
    public async Task A_candidate_that_cannot_be_built_sends_its_members_back_to_one_at_a_time()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Git.OnBuild = static (_, _) => throw new GitCommandException("git merge failed with exit code 128");

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Lines.ShouldContain("candidate not built: git merge failed with exit code 128");
        scenario.Git.Calls.Count(static call => call.StartsWith("build ", StringComparison.Ordinal)).ShouldBe(1, "the members are not batched again in this run");
        scenario.Git.Calls.ShouldContain("sync #4");
    }

    [Fact]
    public async Task A_candidate_that_keeps_one_member_is_abandoned()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Git.OnBuild = static (branch, members) => new CandidateBuild(branch, FakeForge.CandidateSha, [members[0]], [members[1]]);

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Lines.ShouldContain("#5 feat/5: EVICTED from the candidate, it conflicts with it");
        scenario.Lines.ShouldContain("candidate abandoned: 1 of 2 members were evicted");
        scenario.Forge.CallsOf("open").ShouldBeEmpty("a candidate of one costs a pull request to learn what the round of that member says");
        scenario.Forge.Calls.ShouldContain("delete train/candidate-4-5");
    }

    [Fact]
    public async Task A_candidate_whose_pull_request_cannot_be_opened_leaves_no_branch()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Forge.Fault = static call => call == "open" ? new ForgeException("the branch is protected", 422) : null;

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Lines.ShouldContain("candidate pull request not opened: the branch is protected");
        scenario.Forge.Calls.ShouldContain("delete train/candidate-4-5");
    }

    [Fact]
    public async Task A_candidate_under_which_the_trunk_moved_is_rebuilt_and_blames_no_member()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Forge.Behind[FakeForge.CandidateSha] = 1;
        scenario.Forge.Fault = call =>
        {
            if (call == "close #100")
            {
                scenario.Forge.Behind[FakeForge.CandidateSha] = 0;
            }

            return null;
        };

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeTrue();
        scenario.Lines.ShouldContain("candidate #100: main moved under it, rebuilding");
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #101 candidate-sha FastForwardOnly"]);
    }

    [Fact]
    public async Task A_candidate_whose_checks_run_is_waited_for()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Forge.CandidateState = "pending";

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.QueueEmptied.ShouldBeFalse();
        scenario.Lines.ShouldContain("waiting on candidate #100 (pending)");
        scenario.Forge.CallsOf("merge").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_candidate_that_someone_closed_is_built_again()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 1);
        scenario.Forge.CandidateState = "pending";
        var closed = false;
        scenario.Forge.Fault = call =>
        {
            if (call == "list" && !closed && scenario.Forge.CallsOf("open").Length == 1)
            {
                closed = true;
                scenario.Forge.CandidateState = "success";
                _ = scenario.Forge.Close(100, CancellationToken.None);
            }

            return null;
        };

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Lines.ShouldContain("candidate #100 is no longer open; reading the queue again");
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #101 candidate-sha FastForwardOnly"]);
    }

    [Fact]
    public async Task A_re_sync_that_needs_its_author_parks_the_pull_request()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Git.SyncAnswer = new SyncOutcome("the rebase onto origin/main conflicts and needs its author", null);

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Parked[4].ShouldBe("the rebase onto origin/main conflicts and needs its author");
        scenario.Git.Calls.ShouldBe(["sync #4"]);
    }

    [Fact]
    public async Task A_re_sync_that_fails_twice_on_one_head_parks_the_pull_request()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Git.SyncAnswer = new SyncOutcome(null, "git fetch failed with exit code 128");

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Parked[4].ShouldBe("the re-sync failed 2 rounds running on this head: git fetch failed with exit code 128");
        scenario.Git.Calls.ShouldBe(["sync #4", "sync #4"], "one failure cannot be told from a dropped connection");
    }

    [Fact]
    public async Task A_pull_request_without_a_branch_that_cannot_be_read_after_its_push_is_parked()
    {
        // Arrange
        var scenario = new TrainScenario { Policy = Rows.Policy with { AcceptBranchless = true } };
        scenario.Forge.Add(3, behind: 1, head: "refs/pull/3/head", topic: "change");
        scenario.Forge.Fault = static call => call == "read #3" ? new ForgeException("timeout") : null;

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.Parked.Keys.ShouldBe([3L], "nothing shows that the push moved it");
        scenario.Forge.CallsOf("merge").ShouldBeEmpty();
    }
}
