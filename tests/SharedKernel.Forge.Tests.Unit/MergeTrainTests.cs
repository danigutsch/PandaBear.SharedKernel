namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards what a run of the merge train does to the forge.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class MergeTrainTests
{
    [Fact]
    public async Task Ready_pull_requests_land_one_per_round_each_at_the_head_that_was_judged()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2);

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #1 sha1 Merge", "merge #2 sha2 Merge"], "the forge refuses a merge whose head moved only when the judged head is sent with it");
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_green_pull_request_from_another_repository_is_never_landed()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(7, fromFork: true);

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("green checks say nothing about who may land a pull request");
        scenario.Forge.ChecksRead.ShouldBeEmpty();
        scenario.Lines.ShouldContain("#7 is left alone: " + QueueSurvey.RefusedFork);
    }

    [Fact]
    public async Task A_head_name_from_another_repository_never_selects_a_branch_of_this_repository()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Branches["train/candidate-1"] = new ForgeBranch("own", []);
        scenario.Forge.Branches["feat/1"] = new ForgeBranch("own", []);
        scenario.Forge.Add(7, head: "train/candidate-1", fromFork: true);
        scenario.Forge.Add(8, head: "feat/1", fromFork: true);
        scenario.Forge.Add(9, state: "pending", @base: "feat/1");

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("a head that looks like a stale candidate would otherwise be closed and the branch of that name deleted here");
        scenario.Forge.Branches.Keys.ShouldContain("train/candidate-1");
    }

    [Fact]
    public async Task A_pull_request_without_a_branch_lands_only_where_the_policy_accepts_it()
    {
        // Arrange
        var refusing = new TrainScenario();
        refusing.Forge.Add(3, head: "refs/pull/3/head");
        var accepting = new TrainScenario { Policy = Rows.Policy with { AcceptBranchless = true } };
        accepting.Forge.Add(3, head: "refs/pull/3/head", topic: "change");

        // Act
        await refusing.RunTrain(TestContext.Current.CancellationToken);
        await accepting.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        refusing.Forge.Calls.ShouldBeEmpty("such a push needs no write access to the repository");
        accepting.Forge.CallsOf("merge").ShouldHaveSingleItem().ShouldBe("merge #3 sha3 Merge");
    }

    [Fact]
    public async Task A_red_pull_request_is_parked_and_the_run_does_not_succeed()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, state: "failure");
        scenario.Forge.Add(2);

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #2 sha2 Merge"], "a parked pull request does not hold the queue behind it");
        result.Parked.Keys.ToArray().ShouldBe([1L]);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task A_green_child_waits_while_its_parent_is_open()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, state: "pending");
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("the child would merge into the branch of its parent and read merged while the trunk did not move");
        result.QueueEmptied.ShouldBeFalse();
    }

    [Fact]
    public async Task One_behind_pull_request_is_re_synced_and_not_merged()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, behind: 2);

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Git.Calls.ShouldContain("sync #1");
        scenario.Forge.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Four_behind_pull_requests_land_as_one_candidate_with_one_round_of_checks()
    {
        // Arrange
        var scenario = new TrainScenario();
        for (var number = 1; number <= 4; number++)
        {
            scenario.Forge.Add(number, behind: 1);
        }

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Git.Calls.ShouldBe(["build train/candidate-1-2-3-4"]);
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #100 candidate-sha FastForwardOnly"], "the trunk becomes exactly the commit that the checks judged, and no member is rebased or merged on its own");
        scenario.Forge.CallsOf("close").ShouldBe(["close #4", "close #3", "close #2", "close #1"]);
        scenario.Forge.CallsOf("delete").ShouldBe(["delete feat/4", "delete feat/3", "delete feat/2", "delete feat/1"]);
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_red_candidate_is_dropped_and_halved()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.CandidateState = "failure";
        for (var number = 1; number <= 4; number++)
        {
            scenario.Forge.Add(number, behind: 1);
        }

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.CallsOf("merge").ShouldBeEmpty();
        scenario.Git.Calls.Take(2).ShouldBe(["build train/candidate-1-2-3-4", "build train/candidate-1-2"]);
        scenario.Forge.Calls.Take(3).ShouldBe(["open train/candidate-1-2-3-4 onto main", "close #100", "delete train/candidate-1-2-3-4"]);
    }

    [Fact]
    public async Task A_green_draft_is_held_and_is_neither_landed_nor_parked()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, draft: true);
        scenario.Forge.Add(2, behind: 1, draft: true);

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("its author says that it is not ready");
        scenario.Git.Calls.ShouldBeEmpty("a draft is not re-synced and joins no candidate");
        result.Parked.ShouldBeEmpty("a held draft needs nobody to repair anything");
        result.Succeeded.ShouldBeTrue();
        scenario.Lines.ShouldContain("#1 is left alone: " + QueueSurvey.RefusedDraft);
    }

    [Fact]
    public async Task A_green_child_waits_while_its_parent_is_a_draft()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, draft: true);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("the child would merge into the branch of the draft and read merged while the trunk did not move");
    }

    [Fact]
    public async Task A_pull_request_without_a_branch_whose_topic_the_forge_does_not_tell_is_held()
    {
        // Arrange
        var scenario = new TrainScenario { Policy = Rows.Policy with { AcceptBranchless = true } };
        scenario.Forge.Add(3, head: "refs/pull/3/head", topic: null);

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldContain("#3 is left alone: " + QueueSurvey.RefusedTopic);
    }

    [Fact]
    public async Task A_second_pull_request_that_the_forge_opened_for_a_re_synced_commit_is_not_merged()
    {
        // Arrange
        var scenario = new TrainScenario { Policy = Rows.Policy with { AcceptBranchless = true } };
        scenario.Forge.Add(3, behind: 1, head: "refs/pull/3/head", topic: "change");

        // WHY: the forge does not move the pull request for the push: it opens another one, green and level, with the pushed commit.
        scenario.Git.OnSync = () =>
        {
            scenario.Forge.Add(4, head: "refs/pull/4/head", topic: "other");
            scenario.Forge.Rehead(4, "pushedsha3");
        };

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Git.Calls.ShouldBe(["sync #3"]);
        scenario.Forge.CallsOf("merge").ShouldBeEmpty("the same change would land from a pull request that nobody opened");
        result.Parked.Keys.Order().ToArray().ShouldBe([3L, 4L]);
    }

    [Fact]
    public async Task A_green_pull_request_onto_a_branch_that_is_not_the_trunk_is_never_landed()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Branches["release"] = new ForgeBranch("released", []);
        scenario.Forge.Add(1, @base: "release");

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);
        var landed = await scenario.Train().LandOne(1, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("the policy names one branch that this train may move");
        result.Succeeded.ShouldBeTrue();
        landed.ShouldBeFalse();
        scenario.Lines.ShouldContain("#1 is left alone: " + QueueSurvey.RefusedBase);
    }

    [Theory]
    [InlineData("--upload-pack=evil", "main")]
    [InlineData("feat/1", "--upload-pack=evil")]
    public async Task A_pull_request_whose_branch_name_could_be_read_as_an_option_of_git_is_left_alone(string head, string @base)
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Branches[@base] = new ForgeBranch("trunk", []);
        scenario.Forge.Add(1, behind: 1, head: head, @base: @base);

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        scenario.Git.Calls.ShouldBeEmpty("the name would become an argument of git on this machine");
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldContain("#1 is left alone: " + QueueSurvey.RefusedName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_green_child_of_a_pull_request_onto_another_branch_is_never_merged_into_that_branch(bool draft)
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Branches["release"] = new ForgeBranch("released", []);
        scenario.Forge.Add(1, @base: "release", draft: draft);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        await scenario.RunTrain(TestContext.Current.CancellationToken);
        var landed = await scenario.Train().LandOne(2, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBeEmpty("the parent is left alone, so its branch is still the base of the child and no way to the trunk");
        landed.ShouldBeFalse();
    }
}
