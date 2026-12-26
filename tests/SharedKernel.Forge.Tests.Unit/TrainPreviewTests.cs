namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards what the train says it would do without doing it.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TrainPreviewTests
{
    [Fact]
    public async Task A_preview_lists_every_pull_request_and_the_merge_of_this_round()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(3, fromFork: true);

        // Act
        var lines = await scenario.Train().Preview(TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(["#1 feat/1 -> main: success, 0 behind, mergeable", "#3 is left alone: " + QueueSurvey.RefusedFork, "would merge #1"]);
        scenario.Forge.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_preview_names_the_candidate_that_behind_pull_requests_would_form()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);
        scenario.Forge.Add(5, behind: 2);

        // Act
        var lines = await scenario.Train().Preview(TestContext.Current.CancellationToken);

        // Assert
        lines[^1].ShouldBe("would build a candidate of #4 #5");
        scenario.Git.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_preview_names_the_one_pull_request_that_would_be_re_synced()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(4, behind: 1);

        // Act
        var lines = await scenario.Train().Preview(TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(["#4 feat/4 -> main: success, 1 behind, mergeable", "would re-sync #4 feat/4 onto main"]);
    }

    [Fact]
    public async Task A_preview_names_what_would_be_parked()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(2, mergeable: false);

        // Act
        var lines = await scenario.Train().Preview(TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(["#2 feat/2 -> main: success, 0 behind, not mergeable", "would park #2: " + QueuePlanner.ParkConflict]);
    }

    [Fact]
    public async Task A_preview_of_an_empty_queue_says_that_it_is_clear()
    {
        // Act
        var lines = await new TrainScenario().Train().Preview(TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(["queue clear"]);
    }
}
