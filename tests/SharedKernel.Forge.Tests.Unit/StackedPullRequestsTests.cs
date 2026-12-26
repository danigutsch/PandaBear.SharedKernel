namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how a stack is shown and landed.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class StackedPullRequestsTests
{
    [Fact]
    public async Task A_stack_is_shown_bottom_first()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();

        // Act
        var lines = await scenario.Stack().View(3, TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(
        [
            "1. #1 feat/1 -> main: success, 0 behind, mergeable feat: change 1",
            "2. #2 feat/2 -> feat/1: pending, 0 behind, mergeable feat: change 2",
            "3. #3 feat/3 -> feat/2: none, 0 behind, mergeable feat: change 3",
        ]);
    }

    [Fact]
    public async Task Without_force_a_landing_only_describes_the_plan()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();

        // Act
        var possible = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: false, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        possible.ShouldBeTrue();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Git.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stack_lands_with_one_round_of_checks_and_its_layers_close_top_first()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeTrue();
        scenario.Git.Calls.ShouldBe(["build train/candidate-1-2-3 all-or-nothing"], "no layer is rebased, so no layer needs a round of its own");
        scenario.Forge.CallsOf("merge").ShouldBe(["merge #100 candidate-sha FastForwardOnly"]);
        scenario.Forge.CallsOf("close").ShouldBe(["close #3", "close #2", "close #1"], "a pull request is closed before the branch below it goes, so no open pull request loses its base");
        scenario.Forge.CallsOf("delete").ShouldBe(["delete feat/3", "delete feat/2", "delete feat/1"]);
    }

    [Fact]
    public async Task A_stack_whose_candidate_is_red_does_not_land_and_leaves_no_candidate()
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();
        scenario.Forge.CandidateState = "failure";

        // Act
        var landed = await scenario.Stack().Land(3, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Forge.Calls.ShouldBe(["open train/candidate-1-2-3 onto main", "close #100", "delete train/candidate-1-2-3"]);
    }

    [Fact]
    public async Task A_layer_that_conflicts_stops_the_landing_before_anything_is_built()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, mergeable: false);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        var landed = await scenario.Stack().Land(2, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Git.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldHaveSingleItem().ShouldBe("#1 feat/1 conflicts with main; restack first.");
    }

    [Fact]
    public async Task A_pull_request_from_another_repository_is_no_layer_of_a_stack()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, fromFork: true);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        var below = await scenario.Stack().Land(2, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);
        var top = await scenario.Stack().Land(1, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        below.ShouldBeFalse("a head from another repository only shares its name with the base of the child");
        top.ShouldBeFalse();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Git.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("--exec=touch x")]
    [InlineData("main")]
    public async Task An_old_base_that_is_no_object_ID_never_reaches_git(string oldBase)
    {
        // Arrange
        var scenario = TrainScenario.StackOfThree();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>(
            async () => await scenario.Stack().Restack(3, oldBase, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("oldBase");
    }

    [Fact]
    public async Task One_draft_layer_holds_the_whole_stack()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, draft: true);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        var landed = await scenario.Stack().Land(2, TrainScenario.TenRounds, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Git.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldHaveSingleItem().ShouldBe("#1 feat/1 is left alone, so the stack cannot land or be rebased: " + QueueSurvey.RefusedDraft);
    }
}
