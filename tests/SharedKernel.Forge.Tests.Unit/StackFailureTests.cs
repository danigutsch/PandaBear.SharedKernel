namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards what a stack landing does when the candidate, the forge or Git does not do what was asked.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class StackFailureTests
{
    [Fact]
    public async Task A_stack_does_not_land_while_a_train_holds_the_clone()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var journal = new TrainJournal(directory.Path);
        var scenario = TrainScenario.StackOfThree();
        scenario.Journal = journal;
        using var held = journal.TryLock();

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        held.ShouldNotBeNull();
        landed.ShouldBeFalse();
        scenario.Git.Calls.ShouldBeEmpty("a running train closes a candidate that it did not open");
        scenario.Lines[^1].ShouldBe("A merge train is running on this clone and would close the candidate of the stack. Let it finish or stop it, then run the command again.");
    }

    [Fact]
    public async Task A_stack_whose_candidate_cannot_be_built_does_not_land()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Git.OnBuild = static (_, _) => throw new GitCommandException("#2 conflicts with the layers below it");

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines[^1].ShouldBe("candidate not built: #2 conflicts with the layers below it");
    }

    [Fact]
    public async Task A_stack_whose_checks_do_not_finish_in_time_does_not_land_and_leaves_no_candidate()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.CandidateState = "pending";

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.ShouldContain("waiting on candidate #100 (pending)");
        scenario.Lines[^1].ShouldBe("the time is up and the checks of the candidate have not finished; the stack did not land");
        scenario.Forge.Calls.TakeLast(2).ShouldBe(["close #100", "delete train/candidate-1-2-3"]);
    }

    [Fact]
    public async Task A_stack_candidate_under_which_the_trunk_moved_is_rebuilt()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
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
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeTrue();
        scenario.Lines.ShouldContain("candidate #100: main moved under it, rebuilding");
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #101 candidate-sha FastForwardOnly"]);
    }

    [Fact]
    public async Task A_candidate_merge_that_the_forge_refuses_lands_nothing_and_closes_no_layer()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.Fault = static call => call == "merge #100" ? new ForgeException("the base is protected", 405) : null;

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.TakeLast(2).ShouldBe(["candidate #100 merge call: the base is protected", "candidate #100 did not merge"]);
        scenario.Forge.CallsOf("close").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_landed_candidate_that_cannot_be_read_back_closes_no_layer()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.Fault = static call => call == "read #100" ? new ForgeException("timeout") : null;

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines[^1].ShouldBe("candidate #100 read back: timeout");
        scenario.Forge.CallsOf("close").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_layer_that_cannot_be_closed_after_the_landing_is_reported_and_the_others_close()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.Fault = static call => call == "comment #2" ? new ForgeException("timeout") : null;

        // Act
        await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        scenario.Lines.ShouldContain("#2 feat/2: landed, but it could not be read or closed: timeout");
        scenario.Forge.CallsOf("close").ShouldBe(["close #3", "close #1"]);
    }

    [Fact]
    public async Task A_red_candidate_that_cannot_be_closed_or_deleted_is_reported()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.CandidateState = "failure";
        scenario.Forge.Fault = static call => call is "close #100" or "delete train/candidate-1-2-3" ? new ForgeException("timeout") : null;

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.TakeLast(2).ShouldBe(["candidate #100 was not closed: timeout", "branch train/candidate-1-2-3 was not deleted: timeout"]);
    }

    [Fact]
    public async Task A_layer_branch_that_the_forge_keeps_fails_the_landing()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.KeepsBranches = true;

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse("a branch that stayed is a base that no longer leads to the trunk");
        scenario.Forge.CallsOf("merge").ShouldHaveSingleItem();
    }
}
